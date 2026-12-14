namespace DataToDecision.Web.Models.ViewModels;

public class ReportsViewModel
{
    /// <summary>Pre-selected dataset (when coming from the dashboard "Export report").</summary>
    public int? DatasetId { get; set; }

    /// <summary>Datasets that can be exported (status Cleaned).</summary>
    public List<DatasetOptionViewModel> Datasets { get; set; } = new();

    public List<ReportRowViewModel> Reports { get; set; } = new();
}

public class DatasetOptionViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class ReportRowViewModel
{
    public int Id { get; set; }
    public int DatasetId { get; set; }
    public string DatasetName { get; set; } = string.Empty;

    /// <summary>PDF | CSV | XLSX.</summary>
    public string Format { get; set; } = "PDF";
    public DateTime GeneratedAt { get; set; }
    public long? FileSizeBytes { get; set; }
    public string? GeneratedBy { get; set; }
    public int CleaningVersion { get; set; }
    public int MappingVersion { get; set; }
    public bool IsOutdated { get; set; }
}
