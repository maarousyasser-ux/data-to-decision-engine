namespace DataToDecision.Web.Models.Dto;

// Mirrors of the engine contract (docs/api-contract/openapi.yaml). JSON is camelCase.
// "fileRef" is always a path relative to the shared storage root (e.g. "raw/3f2a….csv"), never an absolute path.

/// <summary>POST /profile</summary>
public record ProfileRequest(string FileRef, Dictionary<string, string>? TypeOverrides = null);

public class ProfileResponse
{
    public int RowCount { get; set; }
    public int ColumnCount { get; set; }
    public int QualityScore { get; set; }
    public int MissingCells { get; set; }
    public decimal MissingPct { get; set; }
    public int DuplicateRows { get; set; }
    public int OutlierCount { get; set; }
    public int FormatIssues { get; set; }
    public List<ColumnProfileDto> Columns { get; set; } = new();
}

public class ColumnProfileDto
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Date | Number | Category | Text.</summary>
    public string DetectedType { get; set; } = "Text";
    public decimal MissingPct { get; set; }

    /// <summary>None | Missing | Duplicates | Outliers | Format.</summary>
    public string IssueType { get; set; } = "None";
    public string? IssueDetail { get; set; }
    public string? SuggestedFix { get; set; }
    public string? SuggestedStrategy { get; set; }
    public List<string?> SampleValues { get; set; } = new();
}

/// <summary>Error body returned by the engine on 4xx/5xx.</summary>
public class EngineErrorDto
{
    public string? Error { get; set; }
    public string? Detail { get; set; }
}
