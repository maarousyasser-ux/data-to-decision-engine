using DataToDecision.Web.Models.Entities;

namespace DataToDecision.Web.Services.Reports;

public interface IReportService
{
    public static readonly string[] Formats = { "PDF", "CSV", "XLSX" };

    /// <summary>Generates a PDF report or exports the cleaned dataset (CSV / XLSX), stores it under
    /// reports/ and records it in the history. The dataset must be cleaned.</summary>
    Task<Report> GenerateAsync(Dataset dataset, string format, string userId, IReadOnlyList<ChartImage>? charts = null, CancellationToken ct = default);

    /// <summary>Content type and download name of a stored report.</summary>
    (string ContentType, string FileName) DescribeDownload(Report report, Dataset dataset);
}
