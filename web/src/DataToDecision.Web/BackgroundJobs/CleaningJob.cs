using DataToDecision.Web.Data;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Datasets;
using DataToDecision.Web.Services.Engine;
using DataToDecision.Web.Services.Storage;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.BackgroundJobs;

/// <summary>Apply all steps: the engine re-reads the RAW file, replays the active steps in order and writes
/// a new cleaned file. The previous cleaned file is deleted only once the new one exists.</summary>
public class CleaningJob
{
    private readonly AppDbContext _db;
    private readonly IPythonEngineClient _engine;
    private readonly IFileStorageService _storage;
    private readonly IDatasetService _datasets;
    private readonly JobProgressTracker _progress;
    private readonly ILogger<CleaningJob> _logger;

    public CleaningJob(AppDbContext db, IPythonEngineClient engine, IFileStorageService storage, IDatasetService datasets,
        JobProgressTracker progress, ILogger<CleaningJob> logger)
    {
        _db = db;
        _engine = engine;
        _storage = storage;
        _datasets = datasets;
        _progress = progress;
        _logger = logger;
    }

    public static List<CleanStepDto> ToDto(IEnumerable<CleaningStep> steps) => steps
        .Where(s => s.IsActive)
        .OrderBy(s => s.Order)
        .Select(s => new CleanStepDto
        {
            Order = s.Order,
            ColumnName = s.ColumnName,
            Action = s.Action,
            Parameters = StepParameters.Parse(s.Parameters),
        })
        .ToList();

    /// <returns>The user message when the job failed, null on success.</returns>
    public async Task<string?> RunAsync(int datasetId, CancellationToken ct)
    {
        var dataset = await _db.Datasets.Include(d => d.CleaningSteps).FirstOrDefaultAsync(d => d.Id == datasetId, ct);
        if (dataset is null) return null;

        var previousStatus = dataset.CleanedFilePath is null ? DatasetStatuses.NeedsCleaning : DatasetStatuses.Cleaned;
        dataset.Status = DatasetStatuses.Cleaning;
        dataset.ErrorMessage = null;
        await _db.SaveChangesAsync(ct);
        _progress.Set(datasetId, 15);

        var outputRef = _storage.NewCleanedRef();
        CleanApplyResponse result;
        try
        {
            result = await _engine.ApplyCleanAsync(new CleanApplyRequest
            {
                FileRef = dataset.SourceFilePath,
                OutputRef = outputRef,
                Steps = ToDto(dataset.CleaningSteps),
            }, ct);
        }
        catch (EngineException ex)
        {
            _logger.LogWarning(ex, "Cleaning failed for dataset {DatasetId}", datasetId);
            dataset.Status = previousStatus;
            dataset.ErrorMessage = "Applying the steps failed: " + ex.Message;
            await _db.SaveChangesAsync(ct);
            _progress.Clear(datasetId);
            return dataset.ErrorMessage;
        }
        _progress.Set(datasetId, 75);

        var oldCleaned = dataset.CleanedFilePath;
        dataset.CleanedFilePath = string.IsNullOrEmpty(result.OutputRef) ? outputRef : result.OutputRef;
        dataset.QualityScore = result.QualityScore;
        dataset.RowCount = result.RowCount;
        dataset.ColumnCount = result.ColumnCount;
        dataset.Status = DatasetStatuses.Cleaned;
        foreach (var stepResult in result.StepResults)
        {
            var step = dataset.CleaningSteps.FirstOrDefault(s => s.Order == stepResult.Order);
            if (step is not null) step.AffectedRows = stepResult.AffectedRows;
        }
        await _db.SaveChangesAsync(ct);

        if (oldCleaned is not null && oldCleaned != dataset.CleanedFilePath)
        {
            try { _storage.Delete(oldCleaned); }
            catch (IOException ex) { _logger.LogWarning(ex, "Could not delete old cleaned file {FileRef}", oldCleaned); }
        }

        // KPI and insights built on the previous data are now stale until "Recalculate" (RF-54, RF-55).
        dataset.CleaningVersion++;
        dataset.LastActivityAt = DateTime.UtcNow;
        await _datasets.MarkStaleAsync(dataset.Id, ct);

        _progress.Clear(datasetId);
        _logger.LogInformation("Dataset {DatasetId} cleaned: score {Score}", datasetId, result.QualityScore);
        return null;
    }
}
