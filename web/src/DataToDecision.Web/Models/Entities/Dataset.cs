using DataToDecision.Web.Models.ViewModels;

namespace DataToDecision.Web.Models.Entities;

public class Dataset
{
    public int Id { get; set; }

    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    /// <summary>Original file name, for display only (never used to build a path).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Storage reference of the raw file, e.g. "raw/3f2a….csv". Read-only, never modified.</summary>
    public string RawFilePath { get; set; } = string.Empty;

    /// <summary>Storage reference of the cleaned file, e.g. "cleaned/3f2a….csv".</summary>
    public string? CleanedFilePath { get; set; }

    public long FileSizeBytes { get; set; }
    public string FileType { get; set; } = "CSV";

    // How the raw file is read. The raw file itself is never modified.
    public string? Encoding { get; set; }
    public string? Delimiter { get; set; }
    public string? SheetName { get; set; }
    public int HeaderRow { get; set; } = 1;

    /// <summary>Normalized UTF-8 comma CSV copy, only when the raw file needs one.</summary>
    public string? PreparedFilePath { get; set; }

    public int CleaningVersion { get; set; }
    public int MappingVersion { get; set; }
    public bool IsSample { get; set; }

    /// <summary>The user confirmed that one row is one order (used when no OrderId column exists).</summary>
    public bool OneRowPerOrder { get; set; }

    public DateTime LastActivityAt { get; set; } = DateTime.UtcNow;
    public int? RowCount { get; set; }
    public int? ColumnCount { get; set; }

    /// <summary>Score of the raw file (profiling).</summary>
    public int? InitialQualityScore { get; set; }

    /// <summary>Current score: raw score, then score of the cleaned file after Apply all steps.</summary>
    public int? QualityScore { get; set; }

    /// <summary>One of <see cref="DatasetStatuses"/>.</summary>
    public string Status { get; set; } = DatasetStatuses.Uploaded;
    public string? ErrorMessage { get; set; }

    /// <summary>Lower-cased, sorted column names: finds datasets with the same structure (mapping reuse).</summary>
    public string? ColumnSignature { get; set; }

    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;

    public ProfileSummary? ProfileSummary { get; set; }
    public ICollection<ColumnProfile> ColumnProfiles { get; set; } = new List<ColumnProfile>();
    public ICollection<CleaningStep> CleaningSteps { get; set; } = new List<CleaningStep>();
    public ICollection<ColumnMapping> ColumnMappings { get; set; } = new List<ColumnMapping>();
    public ICollection<KpiSnapshot> KpiSnapshots { get; set; } = new List<KpiSnapshot>();
    public ICollection<Insight> Insights { get; set; } = new List<Insight>();
    public ICollection<Report> Reports { get; set; } = new List<Report>();

    /// <summary>File the analysis works on: the cleaned file when it exists, otherwise the raw file.</summary>
    /// <summary>What profiling and cleaning read.</summary>
    public string SourceFilePath => PreparedFilePath ?? RawFilePath;

    public string WorkingFilePath => CleanedFilePath ?? SourceFilePath;

    public ICollection<ProcessingJob> Jobs { get; set; } = new List<ProcessingJob>();
    public ICollection<UserDatasetAccess> Accesses { get; set; } = new List<UserDatasetAccess>();
}
