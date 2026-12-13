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

    public DashboardController(AppDbContext db, IDatasetService datasets, IPythonEngineClient engine)
    {
        _db = db;
        _datasets = datasets;
        _engine = engine;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int id, DashboardFilterViewModel filter, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Read, ct);
        if (dataset is null) return NotFound();

        var mapping = await _datasets.GetMappingAsync(id, ct);
        if (!mapping.ContainsValue(MappingRoles.Date) || !mapping.ContainsValue(MappingRoles.Amount))
        {
            if (User.CanEdit() && (User.IsAdmin() || dataset.UserId == User.GetUserId()))
            {
                TempData["Error"] = "Map the Date and Amount columns first to build the dashboard.";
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

        var insights = await _db.Insights.AsNoTracking().Where(i => i.DatasetId == id && i.Status == "Open").ToListAsync(ct);
        var currency = "MAD";

        return View(new DashboardViewModel
        {
            DatasetId = dataset.Id,
            DatasetName = dataset.Name,
            Currency = currency,
            PeriodLabel = analysis.CurrentPeriod is null ? null
                : analysis.PreviousPeriod is null ? MonthLabel(analysis.CurrentPeriod)
                : $"{MonthLabel(analysis.CurrentPeriod)} vs {MonthLabel(analysis.PreviousPeriod)}",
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

    internal static List<KpiCardViewModel> BuildKpis(KpiDto k, Dictionary<string, string> mapping, string currency) => new()
    {
        new() { Label = "Total revenue", Value = Money(k.Revenue, currency), DeltaPct = k.RevenueDeltaPct, Tone = "primary",
                Hint = mapping.ContainsValue(MappingRoles.Quantity) ? "Quantity × amount" : "Sum of amounts" },
        new() { Label = "Orders", Value = k.Orders.ToString("N0", En), DeltaPct = k.OrdersDeltaPct, Tone = "primary",
                Hint = mapping.ContainsValue(MappingRoles.OrderId) ? "Distinct order ids" : "One row = one order" },
        new() { Label = "Average basket", Value = Money(k.AvgBasket, currency), DeltaPct = k.AvgBasketDeltaPct, Tone = "primary" },
        new() { Label = "Return rate", Value = k.ReturnRate is { } r ? r.ToString("0.#", En) + " %" : "N/A", DeltaPct = k.ReturnRateDeltaPct,
                HigherIsBetter = false, Tone = k.ReturnRate > 5 ? "warning" : "primary",
                IsAvailable = k.ReturnRate is not null, UnavailableReason = "Map a Return column to compute it." },
    };

    private static string Money(decimal value, string currency) => value switch
    {
        >= 1_000_000 => (value / 1_000_000).ToString("0.##", En) + " M " + currency,
        >= 10_000 => (value / 1_000).ToString("0.#", En) + " k " + currency,
        _ => value.ToString("N0", En) + " " + currency,
    };

    private static string MonthLabel(string period) =>
        DateTime.TryParseExact(period, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d.ToString("MMM yyyy", En)
            : period;
}
