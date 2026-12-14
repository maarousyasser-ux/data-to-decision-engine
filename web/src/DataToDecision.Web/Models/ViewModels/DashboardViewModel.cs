namespace DataToDecision.Web.Models.ViewModels;

public class DashboardViewModel
{
    public int DatasetId { get; set; }
    public string DatasetName { get; set; } = string.Empty;

    /// <summary>Label of the compared periods, e.g. "Nov 2026 vs Oct 2026".</summary>
    public string? PeriodLabel { get; set; }

    /// <summary>The 4 KPI: total revenue, orders, average basket, return rate.</summary>
    public List<KpiCardViewModel> Kpis { get; set; } = new();

    public ChartSeriesViewModel MonthlyRevenue { get; set; } = new();

    /// <summary>Same months one year earlier (period comparison). Optional.</summary>
    public ChartSeriesViewModel? PreviousPeriodRevenue { get; set; }

    /// <summary>Revenue by category, sorted descending (= category ranking).</summary>
    public ChartSeriesViewModel CategoryRevenue { get; set; } = new();

    public DashboardFilterViewModel Filter { get; set; } = new();
    public List<string> AvailableCategories { get; set; } = new();
    public List<string> AvailableRegions { get; set; } = new();

    /// <summary>Most important open insights (High first), max 3.</summary>
    public List<InsightItemViewModel> TopInsights { get; set; } = new();

    public string Currency { get; set; } = "MAD";
}

public class ChartSeriesViewModel
{
    public List<string> Labels { get; set; } = new();
    public List<decimal> Values { get; set; } = new();
}

/// <summary>Query string of GET /Dashboard/Index/{id}.</summary>
public class DashboardFilterViewModel
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public string? Category { get; set; }
    public string? Region { get; set; }

    /// <summary>"previousMonth" (default) or "previousYear".</summary>
    public string? Comparison { get; set; }
    public bool IsActive => Comparison == "previousYear" || From is not null || To is not null || !string.IsNullOrEmpty(Category) || !string.IsNullOrEmpty(Region);
}
