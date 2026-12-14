using DataToDecision.Web.Services.Jobs;
using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Data;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Datasets;
using DataToDecision.Web.Services.Engine;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Controllers;

[Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
public class CleaningController : Controller
{
    private readonly AppDbContext _db;
    private readonly IDatasetService _datasets;
    private readonly IPythonEngineClient _engine;
    private readonly IProcessingJobService _jobs;
    private readonly ILogger<CleaningController> _logger;

    public CleaningController(AppDbContext db, IDatasetService datasets, IPythonEngineClient engine, IProcessingJobService jobs, ILogger<CleaningController> logger)
    {
        _db = db;
        _datasets = datasets;
        _engine = engine;
        _jobs = jobs;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Workspace(int id, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (dataset.Status is DatasetStatuses.AwaitingImport or DatasetStatuses.Uploaded or DatasetStatuses.Profiling or DatasetStatuses.Failed)
        {
            return RedirectToAction("Report", "Profiling", new { id });
        }

        // Error of the last Apply all steps (set by CleaningJob), shown once.
        if (dataset.ErrorMessage is not null && dataset.Status != DatasetStatuses.Cleaning)
        {
            TempData["Error"] = dataset.ErrorMessage;
            dataset.ErrorMessage = null;
            await _db.SaveChangesAsync(ct);
        }

        var strategies = CleaningViewModel.DefaultStrategies();
        var labels = strategies.ToDictionary(s => s.Key, s => s.Label);
        var columns = await _db.ColumnProfiles.AsNoTracking().Where(c => c.DatasetId == id).OrderBy(c => c.Position).ToListAsync(ct);
        var steps = await _db.CleaningSteps.AsNoTracking().Where(s => s.DatasetId == id).OrderBy(s => s.Order).ToListAsync(ct);

        return View(new CleaningViewModel
        {
            DatasetId = dataset.Id,
            DatasetName = dataset.Name,
            Status = dataset.Status,
            InitialScore = dataset.InitialQualityScore ?? 0,
            ProjectedScore = dataset.Status == DatasetStatuses.Cleaned ? dataset.QualityScore : null,
            Strategies = strategies,
            Columns = columns.Select(c => new CleaningColumnOptionViewModel
            {
                Name = c.ColumnName,
                Type = c.DetectedType,
                Issue = c.IssueType == "None" ? null : c.IssueDetail ?? c.IssueType,
                SuggestedStrategy = c.SuggestedStrategy,
            }).ToList(),
            Steps = steps.Select(s => new CleaningStepRowViewModel
            {
                Id = s.Id,
                Order = s.Order,
                ColumnName = s.ColumnName,
                Action = s.Action,
                ActionLabel = labels.GetValueOrDefault(s.Action, s.Action),
                Parameters = StepParameters.Describe(s.Parameters),
                AffectedRows = s.AffectedRows,
                CreatedAt = s.CreatedAt,
                Author = s.CreatedBy,
                IsActive = s.IsActive,
            }).ToList(),
        });
    }

    /// <summary>Before/after sample of a step that is not saved yet (JSON, called by cleaning.js).</summary>
    [HttpPost]
    public async Task<IActionResult> Preview([FromBody] CleaningStepInputModel input, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(input.DatasetId, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound(new { error = "Dataset not found." });

        var (step, error) = await BuildStepAsync(input, ct);
        if (error is not null) return BadRequest(new { error });

        var active = await _db.CleaningSteps.AsNoTracking().Where(s => s.DatasetId == dataset.Id).ToListAsync(ct);
        try
        {
            var preview = await _engine.PreviewCleanAsync(new CleanPreviewRequest
            {
                FileRef = dataset.SourceFilePath,
                Steps = CleaningJob.ToDto(active),
                Step = new CleanStepDto
                {
                    Order = active.Count == 0 ? 1 : active.Max(s => s.Order) + 1,
                    ColumnName = step!.ColumnName,
                    Action = step.Action,
                    Parameters = StepParameters.Parse(step.Parameters),
                },
                SampleSize = 10,
            }, ct);
            return Ok(new CleaningPreviewViewModel
            {
                Columns = preview.Columns,
                Before = preview.Before,
                After = preview.After,
                HighlightColumn = preview.HighlightColumn,
                AffectedRows = preview.AffectedRows,
                ProjectedScore = preview.ProjectedScore,
            });
        }
        catch (EngineException ex)
        {
            return StatusCode(ex.IsInputError ? StatusCodes.Status400BadRequest : StatusCodes.Status502BadGateway, new { error = ex.Message });
        }
    }

    [HttpPost]
    public async Task<IActionResult> AddStep(CleaningStepInputModel input, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(input.DatasetId, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (DatasetStatuses.IsBusy(dataset.Status) || dataset.Status == DatasetStatuses.AwaitingImport)
        {
            TempData["Error"] = "The steps are being applied. Wait until it is finished.";
            return RedirectToAction(nameof(Workspace), new { id = dataset.Id });
        }

        var (step, error) = await BuildStepAsync(input, ct);
        if (error is not null)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(Workspace), new { id = dataset.Id });
        }

        var lastOrder = await _db.CleaningSteps.Where(s => s.DatasetId == dataset.Id).MaxAsync(s => (int?)s.Order, ct) ?? 0;
        step!.DatasetId = dataset.Id;
        step.CreatedBy = User.Identity?.Name;
        step.Order = lastOrder + 1;
        _db.CleaningSteps.Add(step);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Step {Order} {Action} added to dataset {DatasetId}", step.Order, step.Action, dataset.Id);
        TempData["Success"] = $"Step {step.Order} added. Click “Apply all steps” to generate the cleaned file.";
        return RedirectToAction(nameof(Workspace), new { id = dataset.Id });
    }

    [HttpPost]
    public async Task<IActionResult> Undo(int datasetId, int stepId, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(datasetId, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (DatasetStatuses.IsBusy(dataset.Status) || dataset.Status == DatasetStatuses.AwaitingImport)
        {
            TempData["Error"] = "The steps are being applied. Wait until it is finished.";
            return RedirectToAction(nameof(Workspace), new { id = datasetId });
        }

        var step = await _db.CleaningSteps.FirstOrDefaultAsync(s => s.Id == stepId && s.DatasetId == datasetId, ct);
        if (step is null) return NotFound();
        if (await _jobs.HasActiveJobAsync(datasetId, ct))
        {
            TempData["Error"] = ProcessingJobService.BusyMessage;
            return RedirectToAction(nameof(Workspace), new { id = datasetId });
        }

        step.IsActive = false;

        // Once a cleaned file exists, Undo replays the remaining steps from the raw file (CDC 7.2).
        var replay = dataset.CleanedFilePath is not null;
        if (replay) dataset.Status = DatasetStatuses.Cleaning;
        await _db.SaveChangesAsync(ct);
        if (replay) await _jobs.TryStartAsync(datasetId, JobKind.Cleaning, ct);

        TempData["Success"] = replay
            ? $"Step {step.Order} undone. The remaining steps are being replayed on the original file."
            : $"Step {step.Order} undone.";
        return RedirectToAction(nameof(Workspace), new { id = datasetId });
    }

    [HttpPost]
    public async Task<IActionResult> ApplyAll(int id, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (DatasetStatuses.IsBusy(dataset.Status) || dataset.Status == DatasetStatuses.AwaitingImport)
        {
            return RedirectToAction(nameof(Workspace), new { id });
        }
        if (!await _db.CleaningSteps.AnyAsync(s => s.DatasetId == id && s.IsActive, ct))
        {
            TempData["Error"] = "Add at least one active step before applying.";
            return RedirectToAction(nameof(Workspace), new { id });
        }

        if (await _jobs.HasActiveJobAsync(id, ct))
        {
            TempData["Error"] = ProcessingJobService.BusyMessage;
            return RedirectToAction(nameof(Workspace), new { id });
        }

        dataset.Status = DatasetStatuses.Cleaning;
        dataset.ErrorMessage = null;
        await _db.SaveChangesAsync(ct);
        await _jobs.TryStartAsync(id, JobKind.Cleaning, ct);
        return RedirectToAction(nameof(Workspace), new { id });
    }

    /// <summary>Validates the strategy, the column and the value against the profile of the dataset.</summary>
    private async Task<(CleaningStep? Step, string? Error)> BuildStepAsync(CleaningStepInputModel input, CancellationToken ct)
    {
        var strategy = CleaningViewModel.DefaultStrategies().FirstOrDefault(s => s.Key == input.Action);
        if (strategy is null) return (null, "Choose a fix.");

        string? columnName = null;
        if (!strategy.IsDatasetWide)
        {
            var column = await _db.ColumnProfiles.AsNoTracking()
                .FirstOrDefaultAsync(c => c.DatasetId == input.DatasetId && c.ColumnName == input.ColumnName, ct);
            if (column is null) return (null, "Choose a column.");
            if (strategy.AppliesTo is not null && strategy.AppliesTo != column.DetectedType)
            {
                return (null, $"“{strategy.Label}” only applies to {strategy.AppliesTo} columns; “{column.ColumnName}” is {column.DetectedType}.");
            }
            columnName = column.ColumnName;
        }

        var parameters = new Dictionary<string, string?>();
        if (strategy.NeedsValue)
        {
            var value = input.Value?.Trim();
            if (string.IsNullOrEmpty(value)) return (null, "Enter the replacement value.");
            if (value.Length > 200) return (null, "The replacement value is too long.");
            parameters["value"] = value;
        }

        return (new CleaningStep
        {
            ColumnName = columnName,
            Action = strategy.Key,
            Parameters = StepParameters.Serialize(parameters),
            IsActive = true,
            CreatedAt = DateTime.UtcNow,
        }, null);
    }
}
