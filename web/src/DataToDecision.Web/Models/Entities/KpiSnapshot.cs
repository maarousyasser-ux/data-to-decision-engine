namespace DataToDecision.Web.Models.Entities;

/// <summary>KPI computed by /analyze when the dashboard is built (no filter).</summary>
public class KpiSnapshot
{
    public int Id { get; set; }
    public int DatasetId { get; set; }
    public Dataset? Dataset { get; set; }

    /// <summary>Last period of the data, e.g. "2026-11".</summary>
    public string Period { get; set; } = string.Empty;

    public decimal Revenue { get; set; }
    public int? Orders { get; set; }
    public decimal? AvgBasket { get; set; }
    public string? PeriodStart { get; set; }
    public string? PeriodEnd { get; set; }
    public int CleaningVersion { get; set; }
    public int MappingVersion { get; set; }
    public bool IsStale { get; set; }
    public decimal? ReturnRate { get; set; }

    /// <summary>Full /analyze response (charts), so the unfiltered dashboard does not call the engine again.</summary>
    public string PayloadJson { get; set; } = "{}";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
