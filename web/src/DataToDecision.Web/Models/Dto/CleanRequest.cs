namespace DataToDecision.Web.Models.Dto;

/// <summary>One cleaning step as sent to the engine (same shape as the CleaningStep entity).</summary>
public class CleanStepDto
{
    public int Order { get; set; }
    public string? ColumnName { get; set; }
    public string Action { get; set; } = string.Empty;

    /// <summary>Free parameters, e.g. { "value": "0" } for fill_constant.</summary>
    public Dictionary<string, string?> Parameters { get; set; } = new();
}

/// <summary>POST /clean/preview — before = raw file + <see cref="Steps"/>, after = before + <see cref="Step"/>.</summary>
public class CleanPreviewRequest
{
    public string FileRef { get; set; } = string.Empty;
    public List<CleanStepDto> Steps { get; set; } = new();
    public CleanStepDto Step { get; set; } = new();
    public int SampleSize { get; set; } = 10;
}

/// <summary>POST /clean/apply — reads the RAW file, replays the active steps in order, writes OutputRef.</summary>
public class CleanApplyRequest
{
    public string FileRef { get; set; } = string.Empty;
    public string OutputRef { get; set; } = string.Empty;
    public List<CleanStepDto> Steps { get; set; } = new();
}
