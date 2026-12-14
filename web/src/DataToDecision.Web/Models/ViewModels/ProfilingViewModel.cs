namespace DataToDecision.Web.Models.ViewModels;

public class ProfilingViewModel
{
    public int DatasetId { get; set; }
    public string DatasetName { get; set; } = string.Empty;
    public string Status { get; set; } = DatasetStatuses.Profiling;
    public string? ErrorMessage { get; set; }

    public int RowCount { get; set; }
    public int ColumnCount { get; set; }

    public int QualityScore { get; set; }
    public int MissingCells { get; set; }
    public decimal MissingPct { get; set; }
    public int DuplicateRows { get; set; }
    public int OutlierCount { get; set; }
    public int FormatIssues { get; set; }

    public List<ColumnProfileRowViewModel> Columns { get; set; } = new();

    /// <summary>False for the Décideur: hides the type override and the Start cleaning button.</summary>
    public bool CanEdit { get; set; } = true;

    public static readonly string[] ColumnTypes = { "Date", "Number", "Category", "Text" };
}

public class ColumnProfileRowViewModel
{
    public string ColumnName { get; set; } = string.Empty;
    public string DetectedType { get; set; } = "Text";
    public decimal MissingPct { get; set; }

    /// <summary>None | Missing | Duplicates | Outliers | Format — drives the colour of the issue chip.</summary>
    public string IssueType { get; set; } = "None";
    public string? IssueDetail { get; set; }
    public string? SuggestedFix { get; set; }
    public int DistinctCount { get; set; }
    public string StatisticsJson { get; set; } = "{}";
}
