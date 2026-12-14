using System.Security.Claims;
using DataToDecision.Web.Models.Entities;

namespace DataToDecision.Web.Services.Datasets;

public enum DatasetAccess
{
    /// <summary>Consult: owner, Admin, Décideur (read-only role).</summary>
    Read,

    /// <summary>Modify: owner (Analyste) or Admin.</summary>
    Edit,
    /// <summary>Download a report or the cleaned data.</summary>
    Export,
}

public record UploadResult(Dataset? Dataset, string? Error)
{
    public bool Succeeded => Dataset is not null;
}

public interface IDatasetService
{
    /// <summary>Datasets the user may see: all for Admin and Décideur, own datasets for the Analyste.</summary>
    IQueryable<Dataset> QueryVisible(ClaimsPrincipal user);

    /// <summary>Returns the dataset, or null when it does not exist or the user has no access
    /// (the caller answers 404 in both cases so that ids of other users are not disclosed).</summary>
    Task<Dataset?> GetAsync(int id, ClaimsPrincipal user, DatasetAccess access, CancellationToken ct = default);

    /// <summary>Checks extension, declared MIME type, size and file signature. Null when valid.</summary>
    Task<string?> ValidateUploadAsync(IFormFile file, CancellationToken ct = default);

    /// <summary>Validates, stores the raw file read-only, creates the dataset and queues the profiling.</summary>
    Task<UploadResult> UploadAsync(IFormFile file, string userId, CancellationToken ct = default);

    /// <summary>Deletes the dataset, its rows (cascade) and every file derived from it.</summary>
    Task DeleteAsync(Dataset dataset, CancellationToken ct = default);

    /// <summary>Calls /analyze and /insights with the saved mapping; stores the KpiSnapshot and the insights.</summary>
    Task<UploadResult> CreateSampleAsync(string userId, CancellationToken ct = default);

    /// <summary>Marks KPI and insights as computed on an older version (RF-55).</summary>
    Task MarkStaleAsync(int datasetId, CancellationToken ct = default);

    Task RefreshAnalyticsAsync(Dataset dataset, CancellationToken ct = default);

    /// <summary>{ columnName: role } of the saved mapping, Ignore excluded.</summary>
    Task<Dictionary<string, string>> GetMappingAsync(int datasetId, CancellationToken ct = default);
}
