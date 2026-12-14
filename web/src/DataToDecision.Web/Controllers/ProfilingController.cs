using DataToDecision.Web.Services.Jobs;
using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Data;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Datasets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Controllers;

public class ProfilingController : Controller
{
    private readonly AppDbContext _db;
    private readonly IDatasetService _datasets;
    private readonly IProcessingJobService _jobs;

    public ProfilingController(AppDbContext db, IDatasetService datasets, IProcessingJobService jobs)
    {
        _db = db;
        _datasets = datasets;
        _jobs = jobs;
    }

    [HttpGet]
    public async Task<IActionResult> Report(int id, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Read, ct);
        if (dataset is null) return NotFound();
        if (dataset.Status == DatasetStatuses.AwaitingImport) return RedirectToAction("Preview", "Datasets", new { id });

        var model = new ProfilingViewModel
        {
            DatasetId = dataset.Id,
            DatasetName = dataset.Name,
            Status = dataset.Status,
            ErrorMessage = dataset.ErrorMessage,
            RowCount = dataset.RowCount ?? 0,
            ColumnCount = dataset.ColumnCount ?? 0,
            CanEdit = User.CanEdit() && (User.IsAdmin() || dataset.UserId == User.GetUserId()),
        };

        var summary = await _db.ProfileSummaries.AsNoTracking().FirstOrDefaultAsync(p => p.DatasetId == id, ct);
        if (summary is not null)
        {
            model.QualityScore = summary.QualityScore;
            model.MissingCells = summary.MissingCells;
            model.MissingPct = summary.MissingPct;
            model.DuplicateRows = summary.DuplicateRows;
            model.OutlierCount = summary.OutlierCount;
            model.FormatIssues = summary.FormatIssues;
            model.Columns = await _db.ColumnProfiles.AsNoTracking()
                .Where(c => c.DatasetId == id)
                .OrderBy(c => c.Position)
                .Select(c => new ColumnProfileRowViewModel
                {
                    ColumnName = c.ColumnName,
                    DetectedType = c.DetectedType,
                    MissingPct = c.MissingPct,
                    IssueType = c.IssueType,
                    IssueDetail = c.IssueDetail,
                    SuggestedFix = c.SuggestedFix,
                    DistinctCount = c.DistinctCount,
                    StatisticsJson = c.StatisticsJson,
                })
                .ToListAsync(ct);
        }
        else if (dataset.Status == DatasetStatuses.NeedsCleaning || dataset.Status == DatasetStatuses.Cleaned)
        {
            model.Status = DatasetStatuses.Failed;
            model.ErrorMessage = "The quality profile is missing. Delete and upload the file again.";
        }

        return View(model);
    }

    /// <summary>Manual correction of a detected type (CDC module 3.A): the profile is recomputed.</summary>
    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> SetType(int datasetId, string columnName, string type, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(datasetId, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (!ProfilingViewModel.ColumnTypes.Contains(type))
        {
            TempData["Error"] = "Unknown column type.";
            return RedirectToAction(nameof(Report), new { id = datasetId });
        }
        if (DatasetStatuses.IsBusy(dataset.Status))
        {
            TempData["Error"] = "The dataset is being processed. Try again when it is finished.";
            return RedirectToAction(nameof(Report), new { id = datasetId });
        }

        var column = await _db.ColumnProfiles.FirstOrDefaultAsync(c => c.DatasetId == datasetId && c.ColumnName == columnName, ct);
        if (column is null) return NotFound();
        if (column.DetectedType == type) return RedirectToAction(nameof(Report), new { id = datasetId });

        if (await _jobs.HasActiveJobAsync(datasetId, ct))
        {
            TempData["Error"] = ProcessingJobService.BusyMessage;
            return RedirectToAction(nameof(Report), new { id = datasetId });
        }

        column.DetectedType = type;
        column.TypeOverridden = true;
        dataset.Status = DatasetStatuses.Profiling;
        await _db.SaveChangesAsync(ct);
        await _jobs.TryStartAsync(datasetId, JobKind.Profiling, ct);

        TempData["Success"] = $"“{columnName}” is now treated as {type}. The profile is being recomputed.";
        return RedirectToAction(nameof(Report), new { id = datasetId });
    }
}
