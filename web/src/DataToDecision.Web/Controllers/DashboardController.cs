using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Infrastructure;
using DataToDecision.Web.Services.Jobs;
using Microsoft.AspNetCore.Authorization;
using System.Globalization;
using System.Text.Json;
using DataToDecision.Web.Data;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Datasets;
using DataToDecision.Web.Services.Engine;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Controllers;

public class DashboardController : Controller
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");

    private readonly AppDbContext _db;
    private readonly IDatasetService _datasets;
    private readonly IPythonEngineClient _engine;
    private readonly IProcessingJobService _jobs;

    public DashboardController(AppDbContext db, IDatasetService datasets, IPythonEngineClient engine, IProcessingJobService jobs)
    {
        _db = db;
        _datasets = datasets;
        _engine = engine;
        _jobs = jobs;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int id, DashboardFilterViewModel filter, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Read, ct);
        if (dataset is null) return NotFound();

        var mapping = await _datasets.GetMappingAsync(id, ct);
        if (!MappingRoles.HasRequired(mapping.Values))
        {
            if (User.CanEdit() && (User.IsAdmin() || dataset.UserId == User.GetUserId()))
            {
                TempData["Error"] = "Map the date and revenue columns first to build the dashboard.";
                return RedirectToAction("Index", "Mapping", new { id });
            }
            TempData["Error"] = "The dashboard of this dataset has not been built yet.";
            return RedirectToAction("Index", "Datasets");
        }

        AnalyzeResponse? analysis = null;
        if (!filter.IsActive)
        {
            var payload = await _db.KpiSnapshots.AsNoTracking().Where(k => k.DatasetId == id)
                .OrderByDescending(k => k.CreatedAt).Select(k => k.PayloadJson).FirstOrDefaultAsync(ct);
            if (payload is not null) analysis = JsonSerializer.Deserialize<AnalyzeResponse>(payload, PythonEngineClient.Json);
        }
        if (analysis is null)
        {
            try
            {
                analysis = await _engine.AnalyzeAsync(new AnalyzeRequest
                {
                    FileRef = dataset.WorkingFilePath,
                    Mapping = mapping,
                    OneRowPerOrder = dataset.OneRowPerOrder,
                    Comparison = filter.Comparison,
                    Filters = filter.IsActive ? new AnalyzeFilters
                    {
                        From = filter.From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        To = filter.To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                        Category = filter.Category,
                        Region = filter.Region,
                    } : null,
                }, ct);
            }
            catch (EngineException ex)
            {
                TempData["Error"] = "The dashboard could not be computed: " + ex.Message;
                return RedirectToAction("Index", "Datasets");
            }
        }

        var insights = await _db.Insights.AsNoTracking().Where(i => i.DatasetId == id && i.Status == "Open" && i.EvaluationStatus == "Evaluated").ToListAsync(ct);
        var currency = "MAD";

        ViewData["Stale"] = await _db.KpiSnapshots.AnyAsync(k => k.DatasetId == id && k.IsStale, ct);
        ViewData["CanRecalculate"] = User.CanEdit() && await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct) is not null;
        ViewData["CanExport"] = await _datasets.GetAsync(id, User, DatasetAccess.Export, ct) is not null;
        ViewData["Busy"] = await _jobs.HasActiveJobAsync(id, ct);

        return View(new DashboardViewModel
        {
            DatasetId = dataset.Id,
            DatasetName = dataset.Name,
            Currency = currency,
            PeriodLabel = analysis.CurrentPeriod is null ? null
                : analysis.PreviousPeriod is null ? MonthLabel(analysis.CurrentPeriod)
                : $"{MonthLabel(analysis.CurrentPeriod)} vs {MonthLabel(analysis.PreviousPeriod)} (reference period)",
            Kpis = BuildKpis(analysis.Kpis, mapping, currency),
            MonthlyRevenue = new ChartSeriesViewModel
            {
                Labels = analysis.Monthly.Select(m => MonthLabel(m.Period)).ToList(),
                Values = analysis.Monthly.Select(m => m.Value).ToList(),
            },
            PreviousPeriodRevenue = analysis.PreviousYearMonthly is { Count: > 0 } prev
                ? new ChartSeriesViewModel { Labels = prev.Select(p => MonthLabel(p.Period)).ToList(), Values = prev.Select(p => p.Value).ToList() }
                : null,
            CategoryRevenue = new ChartSeriesViewModel
            {
                Labels = analysis.ByCategory.Select(c => c.Category).ToList(),
                Values = analysis.ByCategory.Select(c => c.Value).ToList(),
            },
            Filter = filter,
            AvailableCategories = analysis.Categories,
            AvailableRegions = analysis.Regions,
            TopInsights = insights
                .OrderBy(i => Array.IndexOf(InsightSeverities.All, i.Severity))
                .ThenByDescending(i => i.CreatedAt)
                .Take(3)
                .Select(InsightsController.ToViewModel)
                .ToList(),
        });
    }

    internal static List<KpiCardViewModel> BuildKpis(KpiDto k, Dictionary<string, string> mapping, string currency)
    {
        const string noOrders = "Map an OrderId column, or confirm on the Mapping page that one row is one order.";
        return new()
        {
            new() { Label = "Total revenue", Value = Fmt.Money(k.Revenue, currency), DeltaPct = k.RevenueDeltaPct, Tone = "primary",
                    Hint = mapping.ContainsValue(MappingRoles.Amount) ? "Sum of Amount" : "Sum of Quantity × UnitPrice" },
            new() { Label = "Orders", Value = k.Orders is { } o ? Fmt.Int(o) : "N/A", DeltaPct = k.OrdersDeltaPct, Tone = "primary",
                    IsAvailable = k.Orders is not null, UnavailableReason = noOrders,
                    Hint = mapping.ContainsValue(MappingRoles.OrderId) ? "Distinct OrderId values" : "One row = one order" },
            new() { Label = "Average basket", Value = k.AvgBasket is { } b ? Fmt.Money(b, currency) : "N/A", DeltaPct = k.AvgBasketDeltaPct,
                    Tone = "primary", IsAvailable = k.AvgBasket is not null, UnavailableReason = noOrders, Hint = "Revenue ÷ orders" },
            new() { Label = "Return rate", Value = k.ReturnRate is { } r ? Fmt.Number(r, 1) + " %" : "N/A", DeltaPct = k.ReturnRateDeltaPct,
                    HigherIsBetter = false, Tone = k.ReturnRate > 5 ? "warning" : "primary", Hint = "Returned orders ÷ orders × 100",
                    IsAvailable = k.ReturnRate is not null, UnavailableReason = "Map a ReturnStatus column to compute it." },
        };
    }

    /// <summary>Rebuilds KPI and insights in a background job (RF-55, RF-57).</summary>
    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> Recalculate(int id, CancellationToken ct)
    {
        if (await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct) is null) return NotFound();
        if (await _jobs.TryStartAsync(id, JobKind.Analysis, ct))
            TempData["Success"] = "Recalculation started. Refresh the page in a few seconds.";
        else
            TempData["Error"] = ProcessingJobService.BusyMessage;
        return RedirectToAction(nameof(Index), new { id });
    }

    private static string MonthLabel(string period) =>
        DateTime.TryParseExact(period, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("MMM yyyy", En)
            : period;
}
