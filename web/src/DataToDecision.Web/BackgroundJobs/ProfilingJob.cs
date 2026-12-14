using DataToDecision.Web.Services.Storage;
using System.Text.Json;
using DataToDecision.Web.Data;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Engine;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.BackgroundJobs;

/// <summary>Profiles the RAW file with the engine and stores ProfileSummary + ColumnProfiles.</summary>
public class ProfilingJob
{
    private readonly AppDbContext _db;
    private readonly IPythonEngineClient _engine;
    private readonly JobProgressTracker _progress;
    private readonly IFileStorageService _storage;
    private readonly ILogger<ProfilingJob> _logger;

    public ProfilingJob(AppDbContext db, IPythonEngineClient engine, JobProgressTracker progress, ILogger<ProfilingJob> logger,
        IFileStorageService storage)
    {
        _db = db;
        _engine = engine;
        _progress = progress;
        _logger = logger;
        _storage = storage;
    }

    /// <returns>The user message when the job failed, null on success.</returns>
    public async Task<string?> RunAsync(int datasetId, CancellationToken ct)
    {
        var dataset = await _db.Datasets
            .Include(d => d.ColumnProfiles)
            .Include(d => d.ProfileSummary)
            .FirstOrDefaultAsync(d => d.Id == datasetId, ct);
        if (dataset is null) return null;

        dataset.Status = DatasetStatuses.Profiling;
        dataset.ErrorMessage = null;
        await _db.SaveChangesAsync(ct);
        _progress.Set(datasetId, 20);

        // Types corrected by hand survive a new profiling.
        var overrides = dataset.ColumnProfiles
            .Where(c => c.TypeOverridden)
            .ToDictionary(c => c.ColumnName, c => c.DetectedType);

        ProfileResponse profile;
        try
        {
            profile = await _engine.ProfileAsync(new ProfileRequest(dataset.SourceFilePath, overrides.Count > 0 ? overrides : null), ct);
        }
        catch (EngineException ex)
        {
            _logger.LogWarning(ex, "Profiling failed for dataset {DatasetId}", datasetId);
            dataset.Status = DatasetStatuses.Failed;
            dataset.ErrorMessage = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            await _db.SaveChangesAsync(ct);
            _progress.Clear(datasetId);
            return ex.Message;
        }
        _progress.Set(datasetId, 80);

        if (dataset.ProfileSummary is not null) _db.ProfileSummaries.Remove(dataset.ProfileSummary);
        _db.ColumnProfiles.RemoveRange(dataset.ColumnProfiles);

        dataset.ProfileSummary = new ProfileSummary
        {
            MissingCells = profile.MissingCells,
            MissingPct = profile.MissingPct,
            DuplicateRows = profile.DuplicateRows,
            OutlierCount = profile.OutlierCount,
            FormatIssues = profile.FormatIssues,
            QualityScore = profile.QualityScore,
        };
        var stats = ReadStatistics(dataset.SourceFilePath, profile.Columns);
        var position = 0;
        foreach (var c in profile.Columns)
        {
            dataset.ColumnProfiles.Add(new ColumnProfile
            {
                Position = position++,
                ColumnName = c.Name,
                DetectedType = c.DetectedType,
                TypeOverridden = overrides.ContainsKey(c.Name),
                MissingPct = c.MissingPct,
                IssueType = c.IssueType,
                IssueDetail = c.IssueDetail,
                SuggestedFix = c.SuggestedFix,
                SuggestedStrategy = c.SuggestedStrategy,
                DistinctCount = stats.GetValueOrDefault(c.Name)?.Distinct ?? 0,
                StatisticsJson = JsonSerializer.Serialize(stats.GetValueOrDefault(c.Name)),
                SampleValuesJson = JsonSerializer.Serialize(c.SampleValues.Take(5)),
            });
        }

        dataset.RowCount = profile.RowCount;
        dataset.ColumnCount = profile.ColumnCount;
        dataset.InitialQualityScore = profile.QualityScore;
        dataset.QualityScore = dataset.CleanedFilePath is null ? profile.QualityScore : dataset.QualityScore;
        dataset.ColumnSignature = string.Join("|", profile.Columns.Select(c => c.Name.Trim().ToLowerInvariant()).OrderBy(n => n, StringComparer.Ordinal));
        dataset.Status = DatasetStatuses.NeedsCleaning;
        if (dataset.ColumnSignature.Length > 2000) dataset.ColumnSignature = dataset.ColumnSignature[..2000];

        await _db.SaveChangesAsync(ct);
        dataset.LastActivityAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        _progress.Clear(datasetId);
        _logger.LogInformation("Dataset {DatasetId} profiled: {Rows} rows, score {Score}", datasetId, profile.RowCount, profile.QualityScore);
        return null;
    }

    private Dictionary<string, ColumnStatistics> ReadStatistics(string fileRef, List<ColumnProfileDto> columns)
    {
        try
        {
            using var stream = _storage.OpenRead(fileRef);
            return ColumnStatistics.Compute(TabularFile.Read(stream, fileRef), columns);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Descriptive statistics not available for {FileRef}", fileRef);
            return new();
        }
    }
}
