namespace DataToDecision.Web.Models.ViewModels;

/// <summary>Values of Dataset.Status shared by the back-end and the views.</summary>
public static class DatasetStatuses
{
    public const string AwaitingImport = "AwaitingImport";
    public const string Uploaded = "Uploaded";
    public const string Profiling = "Profiling";
    public const string NeedsCleaning = "NeedsCleaning";
    public const string Cleaning = "Cleaning";
    public const string Cleaned = "Cleaned";
    public const string Failed = "Failed";

    public static bool IsBusy(string status) => status is Uploaded or Profiling or Cleaning;
}

public class DatasetListViewModel
{
    public List<DatasetRowViewModel> Datasets { get; set; } = new();

    /// <summary>True for the Admin, who sees every user's datasets (adds an Owner column).</summary>
    public bool ShowOwner { get; set; }

    /// <summary>False for the Décideur (read-only role): hides the upload zone and Delete.</summary>
    public bool CanUpload { get; set; } = true;

    public long MaxUploadBytes { get; set; } = 50L * 1024 * 1024;
    public string[] AllowedExtensions { get; set; } = { ".csv", ".xlsx" };
}

public class DatasetRowViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? RowCount { get; set; }
    public int? ColumnCount { get; set; }
    public int? QualityScore { get; set; }
    public string Status { get; set; } = DatasetStatuses.Uploaded;
    public DateTime UploadedAt { get; set; }
    public DateTime LastActivityAt { get; set; }
    public string FileType { get; set; } = "CSV";
    public long FileSize { get; set; }
    public bool IsSample { get; set; }
    public string? OwnerEmail { get; set; }
    public string? ErrorMessage { get; set; }
}

public record ImportPreviewViewModel(int DatasetId, string DatasetName, string FileType, DataToDecision.Web.Services.Import.ImportPreview Preview);
public record ShareRow(int Id, string Email, string Permission, DateTime GrantedAt);
public record ShareCandidate(string UserId, string Label);
public record DatasetDetailsViewModel(DataToDecision.Web.Models.Entities.Dataset Dataset, string Owner, bool CanEdit,
    List<ShareRow> Shares, List<ShareCandidate> Candidates);
