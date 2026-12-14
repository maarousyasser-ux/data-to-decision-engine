using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Data;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Services.Audit;
using DataToDecision.Web.Services.Import;
using DataToDecision.Web.Services.Jobs;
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
    private readonly AppDbContext _db;
    private readonly IImportService _import;
    private readonly IProcessingJobService _jobs;
    private readonly IAuditService _audit;
    private readonly ILogger<DatasetsController> _logger;

    public DatasetsController(IDatasetService datasets, JobProgressTracker progress, IOptions<StorageOptions> storage,
        AppDbContext db, IImportService import, IProcessingJobService jobs, IAuditService audit, ILogger<DatasetsController> logger)
    {
        _datasets = datasets;
        _progress = progress;
        _storage = storage.Value;
        _db = db;
        _import = import;
        _jobs = jobs;
        _audit = audit;
        _logger = logger;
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
                FileType = d.FileType,
                FileSize = d.FileSizeBytes,
                IsSample = d.IsSample,
                LastActivityAt = d.LastActivityAt,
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

        var redirectUrl = Url.Action(nameof(Preview), new { id = result.Dataset!.Id })!;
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
        await _audit.LogAsync("DatasetDeleted", "Dataset", id, new { dataset.Name }, ct: ct);
        TempData["Success"] = $"“{dataset.Name}” and its derived files have been deleted.";
        return RedirectToAction(nameof(Index));
    }

    // ------------------------------------------------------------------ import preview (RF-48 to RF-53)

    [HttpGet]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> Preview(int id, string? encoding, string? delimiter, string? sheetName, int? headerRow, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (dataset.Status != DatasetStatuses.AwaitingImport) return RedirectToAction("Report", "Profiling", new { id });

        var settings = encoding is null && delimiter is null && sheetName is null && headerRow is null
            ? null
            : new ReadSettings(encoding, delimiter == "tab" ? "\t" : delimiter, sheetName, headerRow ?? 1);
        try
        {
            return View(new ImportPreviewViewModel(dataset.Id, dataset.Name, dataset.FileType, _import.Read(dataset.RawFilePath, settings)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Preview failed for dataset {DatasetId}", id);
            TempData["Error"] = $"“{dataset.Name}” could not be read. Check that it is a valid CSV or XLSX file, then delete it and upload it again.";
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> Confirm(int id, string? encoding, string? delimiter, string? sheetName, int headerRow, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (dataset.Status != DatasetStatuses.AwaitingImport) return RedirectToAction("Report", "Profiling", new { id });

        try
        {
            await _import.PrepareAsync(dataset, new ReadSettings(encoding, delimiter == "tab" ? "\t" : delimiter, sheetName, headerRow), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Import failed for dataset {DatasetId}", id);
            TempData["Error"] = ex is InvalidDataException ? ex.Message : "The file could not be read with these settings.";
            return RedirectToAction(nameof(Preview), new { id });
        }

        dataset.Status = DatasetStatuses.Profiling;
        dataset.LastActivityAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _jobs.TryStartAsync(id, JobKind.Profiling, ct);
        return RedirectToAction("Report", "Profiling", new { id });
    }

    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> Sample(CancellationToken ct)
    {
        var result = await _datasets.CreateSampleAsync(User.GetUserId(), ct);
        if (result.Succeeded) return RedirectToAction("Report", "Profiling", new { id = result.Dataset!.Id });
        TempData["Error"] = result.Error;
        return RedirectToAction(nameof(Index));
    }

    // ------------------------------------------------------------------ details, rename, retry, sharing

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Read, ct);
        if (dataset is null) return NotFound();

        var canEdit = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct) is not null;
        var owner = await _db.Users.Where(u => u.Id == dataset.UserId).Select(u => u.Email).FirstOrDefaultAsync(ct);
        var shares = new List<ShareRow>();
        var candidates = new List<ShareCandidate>();
        if (canEdit)
        {
            shares = await _db.UserDatasetAccesses.Where(a => a.DatasetId == id)
                .Select(a => new ShareRow(a.Id, a.User!.Email!, a.Permission, a.GrantedAt)).ToListAsync(ct);
            candidates = await (from u in _db.Users
                                join ur in _db.UserRoles on u.Id equals ur.UserId
                                join r in _db.Roles on ur.RoleId equals r.Id
                                where r.Name == AppRoles.Decideur && u.IsActive
                                orderby u.Email
                                select new ShareCandidate(u.Id, u.FirstName + " " + u.LastName + " (" + u.Email + ")")).ToListAsync(ct);
        }

        return View(new DatasetDetailsViewModel(dataset, owner ?? "", canEdit, shares, candidates));
    }

    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> Rename(int id, string? name, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        name = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (name.Length is 0 or > 200)
        {
            TempData["Error"] = "The name must have 1 to 200 characters.";
        }
        else
        {
            // Descriptive name only: the stored raw file is not renamed (RF-10A).
            dataset.Name = name;
            dataset.LastActivityAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            TempData["Success"] = "Dataset renamed.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> Retry(int id, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        if (dataset.Status == DatasetStatuses.Failed)
        {
            dataset.Status = DatasetStatuses.Profiling;
            dataset.ErrorMessage = null;
            await _db.SaveChangesAsync(ct);
            if (!await _jobs.TryStartAsync(id, JobKind.Profiling, ct)) TempData["Error"] = ProcessingJobService.BusyMessage;
        }

        return RedirectToAction("Report", "Profiling", new { id });
    }

    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> Share(int id, string? userId, bool allowExport, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();

        var isDecideur = await (from ur in _db.UserRoles
                                join r in _db.Roles on ur.RoleId equals r.Id
                                where ur.UserId == userId && r.Name == AppRoles.Decideur
                                select ur).AnyAsync(ct);
        if (!isDecideur)
        {
            TempData["Error"] = "Choose a Décideur to share with.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var access = await _db.UserDatasetAccesses.FirstOrDefaultAsync(a => a.DatasetId == id && a.UserId == userId, ct);
        if (access is null) _db.UserDatasetAccesses.Add(access = new UserDatasetAccess { DatasetId = id, UserId = userId! });
        access.Permission = allowExport ? AccessPermissions.Export : AccessPermissions.View;
        access.GrantedBy = User.GetUserId();
        access.GrantedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync("DatasetShared", "Dataset", id, new { userId, access.Permission }, ct: ct);
        TempData["Success"] = "Access granted.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [Authorize(Policy = ServiceCollectionExtensions.CanEditPolicy)]
    public async Task<IActionResult> Unshare(int id, int accessId, CancellationToken ct)
    {
        var dataset = await _datasets.GetAsync(id, User, DatasetAccess.Edit, ct);
        if (dataset is null) return NotFound();
        var access = await _db.UserDatasetAccesses.FirstOrDefaultAsync(a => a.Id == accessId && a.DatasetId == id, ct);
        if (access is not null)
        {
            _db.UserDatasetAccesses.Remove(access);
            await _db.SaveChangesAsync(ct);
            await _audit.LogAsync("DatasetUnshared", "Dataset", id, new { access.UserId }, ct: ct);
        }

        return RedirectToAction(nameof(Details), new { id });
    }
}
