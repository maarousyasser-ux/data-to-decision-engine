using DataToDecision.Web.Services.Jobs;
using System.Security.Claims;
using System.Text.Json;
using DataToDecision.Web.BackgroundJobs;
using DataToDecision.Web.Data;
using DataToDecision.Web.Extensions;
using DataToDecision.Web.Models.Dto;
using DataToDecision.Web.Models.Entities;
using DataToDecision.Web.Models.ViewModels;
using DataToDecision.Web.Options;
using DataToDecision.Web.Services.Engine;
using DataToDecision.Web.Services.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DataToDecision.Web.Services.Datasets;

public class DatasetService : IDatasetService
{
    private static readonly Dictionary<string, string[]> AllowedMimeTypes = new()
    {
        [".csv"] = new[] { "text/csv", "text/plain", "application/csv", "application/vnd.ms-excel", "application/octet-stream", "" },
        [".xlsx"] = new[] { "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/zip", "application/octet-stream", "" },
    };

    private readonly AppDbContext _db;
    private readonly IFileStorageService _storage;
    private readonly IPythonEngineClient _engine;
    private readonly IProcessingJobService _jobs;
    private readonly StorageOptions _options;
    private readonly ILogger<DatasetService> _logger;

    public DatasetService(AppDbContext db, IFileStorageService storage, IPythonEngineClient engine,
        IProcessingJobService jobs, IOptions<StorageOptions> options, ILogger<DatasetService> logger)
    {
        _db = db;
        _storage = storage;
        _engine = engine;
        _jobs = jobs;
        _options = options.Value;
        _logger = logger;
    }

    public IQueryable<Dataset> QueryVisible(ClaimsPrincipal user)
    {
        if (user.IsAdmin())
        {
            return _db.Datasets;
        }

        var userId = user.GetUserId();
        // A Décideur only sees what was explicitly shared with them (RF-03).
        return user.IsInRole(AppRoles.Decideur)
            ? _db.Datasets.Where(d => d.Accesses.Any(a => a.UserId == userId))
            : _db.Datasets.Where(d => d.UserId == userId);
    }

    public async Task<Dataset?> GetAsync(int id, ClaimsPrincipal user, DatasetAccess access, CancellationToken ct = default)
    {
        var dataset = await QueryVisible(user).FirstOrDefaultAsync(d => d.Id == id, ct);
        if (dataset is null || access == DatasetAccess.Read || user.IsAdmin()) return dataset;

        var userId = user.GetUserId();
        var owner = user.CanEdit() && dataset.UserId == userId;
        if (access == DatasetAccess.Edit) return owner ? dataset : null;

        return owner || await _db.UserDatasetAccesses.AnyAsync(
            a => a.DatasetId == id && a.UserId == userId && a.Permission == AccessPermissions.Export, ct) ? dataset : null;
    }

    public async Task<string?> ValidateUploadAsync(IFormFile file, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
        {
            return "The file is empty.";
        }
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!_options.AllowedExtensions.Contains(extension))
        {
            return $"“{Path.GetFileName(file.FileName)}” is not supported. Choose a {string.Join(" or ", _options.AllowedExtensions)} file.";
        }
        if (file.Length > _options.MaxUploadBytes)
        {
            return $"The file is {file.Length / 1024.0 / 1024.0:0.#} MB. The maximum size is {_options.MaxUploadBytes / 1024 / 1024} MB.";
        }
        var mime = (file.ContentType ?? "").Split(';')[0].Trim().ToLowerInvariant();
        if (AllowedMimeTypes.TryGetValue(extension, out var allowed) && !allowed.Contains(mime))
        {
            return $"The file type “{mime}” does not match a {extension} file.";
        }

        // The declared type can be faked: check the first bytes of the content.
        var header = new byte[4096];
        int read;
        await using (var stream = file.OpenReadStream())
        {
            read = await stream.ReadAsync(header, ct);
        }
        var isZip = read >= 4 && header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04;
        if (extension == ".xlsx" && !isZip)
        {
            return "This file is not a valid Excel (.xlsx) workbook.";
        }
        if (extension == ".csv" && (isZip || LooksBinary(header.AsSpan(0, read))))
        {
            return "This file is not a text CSV file.";
        }
        return null;
    }

    public async Task<UploadResult> UploadAsync(IFormFile file, string userId, CancellationToken ct = default)
    {
        var error = await ValidateUploadAsync(file, ct);
        if (error is not null)
        {
            return new UploadResult(null, error);
        }

        string rawRef;
        await using (var stream = file.OpenReadStream())
        {
            rawRef = await _storage.SaveRawAsync(stream, Path.GetExtension(file.FileName), ct);
        }

        var dataset = new Dataset
        {
            UserId = userId,
            Name = Path.GetFileName(file.FileName),
            RawFilePath = rawRef,
            FileSizeBytes = file.Length,
            Status = DatasetStatuses.AwaitingImport,
            FileType = Path.GetExtension(file.FileName).TrimStart('.').ToUpperInvariant(),
            UploadedAt = DateTime.UtcNow,
        };
        _db.Datasets.Add(dataset);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Dataset {DatasetId} uploaded by {UserId} ({Bytes} bytes)", dataset.Id, userId, file.Length);
        return new UploadResult(dataset, null);
    }

    public async Task<UploadResult> CreateSampleAsync(string userId, CancellationToken ct = default)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Data", "Samples", "sample_sales.csv");
        if (!File.Exists(source))
        {
            return new UploadResult(null, "The sample dataset is not available.");
        }

        string rawRef;
        await using (var stream = File.OpenRead(source))
        {
            rawRef = await _storage.SaveRawAsync(stream, ".csv", ct);
        }

        var dataset = new Dataset
        {
            UserId = userId,
            Name = "Sample sales.csv",
            RawFilePath = rawRef,
            FileSizeBytes = new FileInfo(source).Length,
            FileType = "CSV",
            Encoding = "utf-8",
            Delimiter = ",",
            IsSample = true,
            Status = DatasetStatuses.Profiling,
        };
        _db.Datasets.Add(dataset);
        await _db.SaveChangesAsync(ct);
        await _jobs.TryStartAsync(dataset.Id, JobKind.Profiling, ct);
        return new UploadResult(dataset, null);
    }

    public async Task MarkStaleAsync(int datasetId, CancellationToken ct = default)
    {
        foreach (var k in await _db.KpiSnapshots.Where(k => k.DatasetId == datasetId).ToListAsync(ct)) k.IsStale = true;
        foreach (var i in await _db.Insights.Where(i => i.DatasetId == datasetId).ToListAsync(ct)) i.IsStale = true;
        await _db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Dataset dataset, CancellationToken ct = default)
    {
        var files = new List<string> { dataset.RawFilePath };
        if (dataset.CleanedFilePath is not null) files.Add(dataset.CleanedFilePath);
        if (dataset.PreparedFilePath is not null) files.Add(dataset.PreparedFilePath);
        files.AddRange(await _db.Reports.Where(r => r.DatasetId == dataset.Id).Select(r => r.FilePath).ToListAsync(ct));

        _db.Datasets.Remove(dataset);
        await _db.SaveChangesAsync(ct);

        foreach (var fileRef in files)
        {
            try
            {
                _storage.Delete(fileRef);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                _logger.LogWarning(ex, "Could not delete file {FileRef} of dataset {DatasetId}", fileRef, dataset.Id);
            }
        }
    }

    public async Task<Dictionary<string, string>> GetMappingAsync(int datasetId, CancellationToken ct = default) =>
        await _db.ColumnMappings
            .Where(m => m.DatasetId == datasetId && m.Role != MappingRoles.Ignore)
            .ToDictionaryAsync(m => m.ColumnName, m => m.Role, ct);

    public async Task RefreshAnalyticsAsync(Dataset dataset, CancellationToken ct = default)
    {
        var mapping = await GetMappingAsync(dataset.Id, ct);
        if (!MappingRoles.HasRequired(mapping.Values))
        {
            return;
        }

        var analysis = await _engine.AnalyzeAsync(new AnalyzeRequest
        {
            FileRef = dataset.WorkingFilePath,
            Mapping = mapping,
            OneRowPerOrder = dataset.OneRowPerOrder,
        }, ct);

        var rules = await _db.RuleSettings
            .Select(r => new RuleConfigDto { RuleKey = r.RuleKey, Threshold = r.Threshold, Enabled = r.IsEnabled })
            .ToListAsync(ct);
        var result = await _engine.InsightsAsync(new InsightsRequest
        {
            FileRef = dataset.WorkingFilePath,
            Mapping = mapping,
            Rules = rules,
            OneRowPerOrder = dataset.OneRowPerOrder,
        }, ct);

        _db.KpiSnapshots.RemoveRange(_db.KpiSnapshots.Where(k => k.DatasetId == dataset.Id));
        _db.KpiSnapshots.Add(new KpiSnapshot
        {
            DatasetId = dataset.Id,
            Period = analysis.CurrentPeriod ?? "",
            PeriodStart = analysis.Monthly.FirstOrDefault()?.Period,
            PeriodEnd = analysis.Monthly.LastOrDefault()?.Period,
            Revenue = analysis.Kpis.Revenue,
            Orders = analysis.Kpis.Orders,
            AvgBasket = analysis.Kpis.AvgBasket,
            ReturnRate = analysis.Kpis.ReturnRate,
            CleaningVersion = dataset.CleaningVersion,
            MappingVersion = dataset.MappingVersion,
            PayloadJson = JsonSerializer.Serialize(analysis, PythonEngineClient.Json),
        });

        // "Done" survives: the same finding keeps its status, a finding that disappeared stays visible as outdated.
        var previous = await _db.Insights.Where(i => i.DatasetId == dataset.Id).ToListAsync(ct);
        var done = previous.Where(i => i.Status == "Done").ToList();
        var fresh = result.Insights.Select(i =>
        {
            var before = done.FirstOrDefault(d => d.RuleKey == i.RuleKey && d.Title == i.Title);
            return new Insight
            {
                DatasetId = dataset.Id,
                RuleKey = i.RuleKey,
                Title = Truncate(i.Title, 200),
                Severity = InsightSeverities.All.Contains(i.Severity) ? i.Severity : InsightSeverities.Info,
                Evidence = Truncate(i.Evidence, 1000),
                Recommendation = Truncate(i.Recommendation, 1000),
                EvaluationStatus = i.EvaluationStatus,
                NotEvaluatedReason = i.NotEvaluatedReason,
                Status = before is null ? "Open" : "Done",
                CompletedAt = before?.CompletedAt,
            };
        }).ToList();

        var keptDone = done.Where(d => !fresh.Any(f => f.RuleKey == d.RuleKey && f.Title == d.Title)).ToList();
        keptDone.ForEach(d => d.IsStale = true);
        _db.Insights.RemoveRange(previous.Except(keptDone));
        _db.Insights.AddRange(fresh);
        await _db.SaveChangesAsync(ct);
    }

    private static bool LooksBinary(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47 }) || bytes.StartsWith("%PDF"u8) || bytes.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
        {
            return true;
        }
        // UTF-16 files contain NUL bytes too; they are rejected (the engine reads UTF-8 / Latin-1).
        return bytes.IndexOf((byte)0) >= 0;
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
}
