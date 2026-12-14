namespace DataToDecision.Web.Models.Dto;

/// <summary>POST /analyze — mapping is { columnName: role } (roles: Date, Amount, Quantity, Category, Region, OrderId, Return).</summary>
public class AnalyzeRequest
{
    public string FileRef { get; set; } = string.Empty;
    public Dictionary<string, string> Mapping { get; set; } = new();
    public AnalyzeFilters? Filters { get; set; }
    public bool OneRowPerOrder { get; set; }
    /// <summary>"previousMonth" (default) or "previousYear" (RF-34A).</summary>
    public string? Comparison { get; set; }
}

public class AnalyzeFilters
{
    /// <summary>yyyy-MM-dd, inclusive.</summary>
    public string? From { get; set; }
    public string? To { get; set; }
    public string? Category { get; set; }
    public string? Region { get; set; }
}

public class AnalyzeResponse
{
    /// <summary>Last month of the (filtered) data, "yyyy-MM".</summary>
    public string? CurrentPeriod { get; set; }
    public string? PreviousPeriod { get; set; }

    public KpiDto Kpis { get; set; } = new();

    /// <summary>Revenue per month, chronological ("yyyy-MM").</summary>
    public List<PeriodValueDto> Monthly { get; set; } = new();

    /// <summary>Same months one year earlier (aligned on Monthly), when available.</summary>
    public List<PeriodValueDto>? PreviousYearMonthly { get; set; }

    /// <summary>Revenue by category, sorted descending.</summary>
    public List<CategoryValueDto> ByCategory { get; set; } = new();

    /// <summary>Distinct values for the filters.</summary>
    public List<string> Categories { get; set; } = new();
    public List<string> Regions { get; set; } = new();
}

public class KpiDto
{
    public decimal Revenue { get; set; }
    public int? Orders { get; set; }
    public decimal? AvgBasket { get; set; }

    /// <summary>Percent (6.8 = 6.8 %). Null when no Return column is mapped.</summary>
    public decimal? ReturnRate { get; set; }

    /// <summary>Variation of the last month vs the previous month, in percent.</summary>
    public decimal? RevenueDeltaPct { get; set; }
    public decimal? OrdersDeltaPct { get; set; }
    public decimal? AvgBasketDeltaPct { get; set; }

    /// <summary>Difference in percentage points, not a percent change.</summary>
    public decimal? ReturnRateDeltaPct { get; set; }
}

public class PeriodValueDto
{
    public string Period { get; set; } = string.Empty;
    public decimal Value { get; set; }
}

public class CategoryValueDto
{
    public string Category { get; set; } = string.Empty;
    public decimal Value { get; set; }
}
