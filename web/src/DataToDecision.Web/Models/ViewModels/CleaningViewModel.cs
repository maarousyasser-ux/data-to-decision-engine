namespace DataToDecision.Web.Models.ViewModels;

public class CleaningViewModel
{
    public int DatasetId { get; set; }
    public string DatasetName { get; set; } = string.Empty;
    public string Status { get; set; } = DatasetStatuses.NeedsCleaning;

    /// <summary>Score of the raw file (profiling) — left side of the "62 → 91" indicator.</summary>
    public int InitialScore { get; set; }

    /// <summary>Score expected after the active steps (last preview or apply) — right side of the indicator.</summary>
    public int? ProjectedScore { get; set; }

    public List<CleaningColumnOptionViewModel> Columns { get; set; } = new();
    public List<CleaningStrategyViewModel> Strategies { get; set; } = DefaultStrategies();
    public List<CleaningStepRowViewModel> Steps { get; set; } = new();

    /// <summary>Optional before/after sample rendered on first load; cleaning.js refreshes it.</summary>
    public CleaningPreviewViewModel? Preview { get; set; }

    public int ActiveStepCount => Steps.Count(s => s.IsActive);

    /// <summary>Default list of fixes (CDC module 4). Keys must match the engine registry.</summary>
    public static List<CleaningStrategyViewModel> DefaultStrategies() => new()
    {
        new() { Key = "fill_median", Label = "Fill missing with median", Group = "Missing values", AppliesTo = "Number" },
        new() { Key = "fill_mean", Label = "Fill missing with mean", Group = "Missing values", AppliesTo = "Number" },
        new() { Key = "fill_mode", Label = "Fill missing with mode", Group = "Missing values" },
        new() { Key = "fill_constant", Label = "Fill missing with a constant", Group = "Missing values", NeedsValue = true },
        new() { Key = "drop_missing_rows", Label = "Drop rows with missing values", Group = "Missing values" },
        new() { Key = "cap_iqr", Label = "Cap outliers to IQR limits", Group = "Outliers", AppliesTo = "Number" },
        new() { Key = "drop_outliers", Label = "Drop outlier rows", Group = "Outliers", AppliesTo = "Number" },
        new() { Key = "dedupe_keep_first", Label = "Remove duplicates (keep first)", Group = "Duplicates", IsDatasetWide = true },
        new() { Key = "dedupe_keep_last", Label = "Remove duplicates (keep last)", Group = "Duplicates", IsDatasetWide = true },
        new() { Key = "standardize_dates", Label = "Standardize dates (YYYY-MM-DD)", Group = "Formats", AppliesTo = "Date" },
        new() { Key = "normalize_case", Label = "Normalize case (UPPERCASE)", Group = "Formats", AppliesTo = "Category" },
        new() { Key = "trim_whitespace", Label = "Trim spaces", Group = "Formats" },
    };
}

public class CleaningColumnOptionViewModel
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "Text";
    public string? Issue { get; set; }
    public string? SuggestedStrategy { get; set; }
}

public class CleaningStrategyViewModel
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Group { get; set; } = string.Empty;

    /// <summary>Column type the fix applies to; null = any type.</summary>
    public string? AppliesTo { get; set; }

    /// <summary>True when the fix needs a value from the user (constant).</summary>
    public bool NeedsValue { get; set; }

    /// <summary>True when the fix works on whole rows (duplicates): no column to choose.</summary>
    public bool IsDatasetWide { get; set; }
}

public class CleaningStepRowViewModel
{
    public int Id { get; set; }
    public int Order { get; set; }
    public string? ColumnName { get; set; }
    public string Action { get; set; } = string.Empty;
    public string ActionLabel { get; set; } = string.Empty;
    public string? Parameters { get; set; }
    public int AffectedRows { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? Author { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Same shape as the JSON returned by POST /Cleaning/Preview.</summary>
public class CleaningPreviewViewModel
{
    public List<string> Columns { get; set; } = new();
    public List<List<string?>> Before { get; set; } = new();

    /// <summary>Same rows as Before, same order; a null row means the step removes it.</summary>
    public List<List<string?>?> After { get; set; } = new();
    public string? HighlightColumn { get; set; }
    public int AffectedRows { get; set; }
    public int? ProjectedScore { get; set; }
}

/// <summary>Body of POST /Cleaning/AddStep (form) and POST /Cleaning/Preview (JSON).</summary>
public class CleaningStepInputModel
{
    public int DatasetId { get; set; }
    public string? ColumnName { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? Value { get; set; }
}
