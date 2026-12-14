using DataToDecision.Web.Data;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Datasets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Controllers;

public class InsightsController : Controller
{
    private static readonly string[] Filters = { "All", "High", "Medium", "Info", "Done" };

    private readonly AppDbContext _db;
    private readonly IDatasetService _datasets;

    public InsightsController(AppDbContext db, IDatasetService datasets)
    {
        _db = db;
        _datasets = datasets;
    }

    /// <summary>Insights of one dataset, or of every visible dataset when id is omitted.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(int? id, string? severity, CancellationToken ct)
    {
        var visible = _datasets.QueryVisible(User);
        string? datasetName = null;
        if (id is not null)
        {
            var dataset = await _datasets.GetAsync(id.Value, User, DatasetAccess.Read, ct);
            if (dataset is null) return NotFound();
            datasetName = dataset.Name;
            visible = visible.Where(d => d.Id == id);
        }

        var insights = await _db.Insights.AsNoTracking()
            .Where(i => visible.Any(d => d.Id == i.DatasetId))
            .Include(i => i.Dataset)
            .ToListAsync(ct);

        ViewData["Stale"] = id is not null && await _db.KpiSnapshots.AnyAsync(k => k.DatasetId == id && k.IsStale, ct);
        ViewData["CanRecalculate"] = id is not null && await _datasets.GetAsync(id.Value, User, DatasetAccess.Edit, ct) is not null;

        return View(new InsightsViewModel
        {
            DatasetId = id,
            DatasetName = datasetName,
            Filter = Filters.Contains(severity) ? severity! : "All",
            CanMarkDone = User.CanEdit(),
            Insights = insights.Where(i => i.EvaluationStatus == "Evaluated").Select(ToViewModel).ToList(),
            NotEvaluated = insights.Where(i => i.EvaluationStatus == "NotEvaluated")
                .Select(i => new NotEvaluatedRule(i.Title, i.NotEvaluatedReason ?? "", i.Dataset?.Name)).ToList(),
        });
    }

    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> MarkDone(int id, CancellationToken ct)
    {
        var insight = await _db.Insights.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (insight is null || await _datasets.GetAsync(insight.DatasetId, User, DatasetAccess.Edit, ct) is null)
        {
            return NotFound(new { error = "Insight not found." });
        }

        insight.Status = "Done";
        insight.CompletedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        if (Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase))
        {
            return Ok(new { id, status = insight.Status });
        }
        return RedirectToAction(nameof(Index), new { id = insight.DatasetId });
    }

    internal static InsightItemViewModel ToViewModel(Insight i) => new()
    {
        Id = i.Id,
        RuleKey = i.RuleKey,
        Title = i.Title,
        Severity = i.Severity,
        Evidence = i.Evidence,
        Recommendation = i.Recommendation,
        Status = i.Status,
        IsStale = i.IsStale,
        CreatedAt = i.CreatedAt,
        DatasetName = i.Dataset?.Name,
    };
}
