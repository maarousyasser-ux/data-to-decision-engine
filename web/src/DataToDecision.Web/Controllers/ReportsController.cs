using DataToDecision.Web.Data;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Services.Datasets;
using DataToDecision.Web.Services.Reports;
using DataToDecision.Web.Services.Storage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DataToDecision.Web.Controllers;

/// <summary>Reports and exports. The Décideur may export too (CDC §2.3).</summary>
public class ReportsController : Controller
{
    private readonly AppDbContext _db;
    private readonly IDatasetService _datasets;
    private readonly IReportService _reports;
    private readonly IFileStorageService _storage;
    private readonly ILogger<ReportsController> _logger;

    public ReportsController(AppDbContext db, IDatasetService datasets, IReportService reports, IFileStorageService storage, ILogger<ReportsController> logger)
    {
        _db = db;
        _datasets = datasets;
        _reports = reports;
        _storage = storage;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? datasetId, CancellationToken ct)
    {
        var visible = _datasets.QueryVisible(User);
        var datasets = await visible
            .Where(d => d.CleanedFilePath != null)
            .OrderByDescending(d => d.UploadedAt)
            .Select(d => new DatasetOptionViewModel { Id = d.Id, Name = d.Name })
            .ToListAsync(ct);

        var reports = await _db.Reports.AsNoTracking()
            .Where(r => visible.Any(d => d.Id == r.DatasetId))
            .Where(r => datasetId == null || r.DatasetId == datasetId)
            .OrderByDescending(r => r.GeneratedAt)
            .Select(r => new ReportRowViewModel
            {
                Id = r.Id,
                DatasetId = r.DatasetId,
                DatasetName = r.Dataset!.Name,
                Format = r.Format,
                GeneratedAt = r.GeneratedAt,
                FileSizeBytes = r.FileSizeBytes,
                GeneratedBy = r.GeneratedBy!.Email,
            })
            .Take(200)
            .ToListAsync(ct);

        return View(new ReportsViewModel { DatasetId = datasetId, Datasets = datasets, Reports = reports });
    }

    [HttpPost]
    public async Task<IActionResult> Generate(int datasetId, string format, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(datasetId, User, DatasetAccess.Read, ct);
        if (dataset is null) return NotFound();
        format = (format ?? "PDF").ToUpperInvariant();
        if (!IReportService.Formats.Contains(format))
        {
            TempData["Error"] = "Unknown export format.";
            return RedirectToAction(nameof(Index), new { datasetId });
        }
        if (dataset.CleanedFilePath is null)
        {
            TempData["Error"] = "Apply the cleaning steps before exporting this dataset.";
            return RedirectToAction(nameof(Index), new { datasetId });
        }

        try
        {
            var report = await _reports.GenerateAsync(dataset, format, User.GetUserId(), ct);
            TempData["Success"] = $"{(format == "PDF" ? "PDF report" : format + " export")} of “{dataset.Name}” generated.";
            _logger.LogInformation("Report {ReportId} ({Format}) generated for dataset {DatasetId}", report.Id, format, datasetId);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            _logger.LogError(ex, "Report generation failed for dataset {DatasetId}", datasetId);
            TempData["Error"] = "The report could not be generated. Please try again.";
        }
        return RedirectToAction(nameof(Index), new { datasetId });
    }

    [HttpGet]
    public async Task<IActionResult> Download(int id, CancellationToken ct)
    {
        var report = await _db.Reports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return NotFound();
        var dataset = await _datasets.GetAsync(report.DatasetId, User, DatasetAccess.Read, ct);
        if (dataset is null || !_storage.Exists(report.FilePath)) return NotFound();

        var (contentType, fileName) = _reports.DescribeDownload(report, dataset);
        return File(_storage.OpenRead(report.FilePath), contentType, fileName);
    }
}
