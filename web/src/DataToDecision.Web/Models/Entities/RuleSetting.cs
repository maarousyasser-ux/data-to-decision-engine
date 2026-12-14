namespace DataToDecision.Web.Models.Entities;

/// <summary>Configuration of one insight rule, edited by the Admin and sent to /insights.</summary>
public class RuleSetting
{
    public int Id { get; set; }

    /// <summary>returns_rising | price_spikes | revenue_concentration | basket_decline | seasonal_peak.</summary>
    public string RuleKey { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Threshold { get; set; }
    public string? Unit { get; set; }
    public string Severity { get; set; } = "Info";
    public bool IsEnabled { get; set; } = true;
    public string? UpdatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
