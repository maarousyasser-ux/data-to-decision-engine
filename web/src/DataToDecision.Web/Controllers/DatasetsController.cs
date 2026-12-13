using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Options;
using DataToDecision.Web.Services.Datasets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DataToDecision.Web.Controllers;

public class DatasetsController : Controller
{
    private readonly IDatasetService _datasets;
    private readonly JobProgressTracker _progress;
    private readonly StorageOptions _storage;

    public DatasetsController(IDatasetService datasets, JobProgressTracker progress, IOptions<StorageOptions> storage)
    {
        _datasets = datasets;
        _progress = progress;
        _storage = storage.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var showOwner = User.IsAdmin() || User.IsInRole(AppRoles.Decideur);
        var rows = await _datasets.QueryVisible(User)
            .OrderByDescending(d => d.UploadedAt)
            .Select(d => new DatasetRowViewModel
            {
                Id = d.Id,
                Name = d.Name,
                RowCount = d.RowCount,
                ColumnCount = d.ColumnCount,
                QualityScore = d.QualityScore,
                Status = d.Status,
                UploadedAt = d.UploadedAt,
                OwnerEmail = showOwner ? d.User!.Email : null,
                ErrorMessage = d.Status == DatasetStatuses.Failed ? d.ErrorMessage : null,
            })
            .ToListAsync(ct);

        return View(new DatasetListViewModel
        {
            Datasets = rows,
            ShowOwner = showOwner,
            CanUpload = User.CanEdit(),
            MaxUploadBytes = _storage.MaxUploadBytes,
            AllowedExtensions = _storage.AllowedExtensions,
        });
    }

    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    [RequestSizeLimit(60L * 1024 * 1024)]
    public async Task<IActionResult> Upload(IFormFile? file, CancellationToken ct)
    {
        var wantsJson = Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);
        if (file is null)
        {
            return Fail("Choose a file to upload.");
        }

        var result = await _datasets.UploadAsync(file, User.GetUserId(), ct);
        if (!result.Succeeded)
        {
            return Fail(result.Error!);
        }

        var redirectUrl = Url.Action("Report", "Profiling", new { id = result.Dataset!.Id })!;
        return wantsJson ? Ok(new { id = result.Dataset.Id, redirectUrl }) : Redirect(redirectUrl);

        IActionResult Fail(string error)
        {
            if (wantsJson) return BadRequest(new { error });
            TempData["Error"] = error;
            return RedirectToAction(nameof(Index));
        }
    }

    /// <summary>Polled by site.js while a dataset is being profiled or cleaned.</summary>
    [HttpGet]
    public async Task<IActionResult> Status(int id, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Read, ct);
        if (dataset is null) return NotFound(new { error = "Dataset not found." });
        return Ok(new
        {
            status = dataset.Status,
            progress = _progress.Get(id),
            qualityScore = dataset.QualityScore,
            rowCount = dataset.RowCount,
        });
    }

    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (DatasetStatuses.IsBusy(dataset.Status))
        {
            TempData["Error"] = $"“{dataset.Name}” is being processed. Wait until it is finished to delete it.";
            return RedirectToAction(nameof(Index));
        }

        await _datasets.DeleteAsync(dataset, ct);
        TempData["Success"] = $"“{dataset.Name}” and its derived files have been deleted.";
        return RedirectToAction(nameof(Index));
    }
}
