namespace DataToDecision.Web.Models.Dto;

/// <summary>Response of POST /clean/preview.</summary>
public class CleanPreviewResponse
{
    public List<string> Columns { get; set; } = new();
    public List<List<string?>> Before { get; set; } = new();

    /// <summary>Same rows as Before; null = row removed by the step.</summary>
    public List<List<string?>?> After { get; set; } = new();
    public string? HighlightColumn { get; set; }

    /// <summary>Rows affected by the new step in the whole file.</summary>
    public int AffectedRows { get; set; }

    /// <summary>Quality score after all steps including the new one.</summary>
    public int? ProjectedScore { get; set; }
}

/// <summary>Response of POST /clean/apply.</summary>
public class CleanApplyResponse
{
    public string OutputRef { get; set; } = string.Empty;
    public int RowCount { get; set; }
    public int ColumnCount { get; set; }
    public int QualityScore { get; set; }
    public List<StepResultDto> StepResults { get; set; } = new();
}

public class StepResultDto
{
    public int Order { get; set; }
    public int AffectedRows { get; set; }
}
