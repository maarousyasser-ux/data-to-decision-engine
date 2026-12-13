namespace DataToDecision.Web.Models.ViewModels;

/// <summary>Model of the shared _KpiCard partial (Profiling and Dashboard screens).</summary>
public class KpiCardViewModel
{
    public string Label { get; set; } = string.Empty;
    public string Value { get; set; } = "—";

    /// <summary>Small text under the value, e.g. "120 cells" or "vs previous month".</summary>
    public string? Hint { get; set; }

    /// <summary>Variation vs previous period, in percent (12.5 = +12.5 %). Null hides the delta.</summary>
    public decimal? DeltaPct { get; set; }

    /// <summary>True when a rise is good news (revenue), false when it is bad news (return rate).</summary>
    public bool HigherIsBetter { get; set; } = true;

    /// <summary>neutral | good | warning | danger — colours the accent bar of the card.</summary>
    public string Tone { get; set; } = "neutral";

    /// <summary>False when the KPI cannot be computed (required column not mapped).</summary>
    public bool IsAvailable { get; set; } = true;
    public string? UnavailableReason { get; set; }
}
