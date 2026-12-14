using System.Security.Claims;
using System.Text.Json;
using DataToDecision.Web.Data;
using DataToDecision.Web.Models.Entities;

namespace DataToDecision.Web.Services.Audit;

public interface IAuditService
{
    /// <summary>Records a sensitive operation. The actor defaults to the signed-in user.</summary>
    Task LogAsync(string action, string? entityType = null, object? entityId = null, object? metadata = null,
        ApplicationUser? actor = null, CancellationToken ct = default);
}

public class AuditService : IAuditService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _http;

    public AuditService(AppDbContext db, IHttpContextAccessor http)
    {
        _db = db;
        _http = http;
    }

    public async Task LogAsync(string action, string? entityType = null, object? entityId = null, object? metadata = null,
        ApplicationUser? actor = null, CancellationToken ct = default)
    {
        var user = _http.HttpContext?.User;
        var json = metadata is null ? null : JsonSerializer.Serialize(metadata);
        _db.AuditLogs.Add(new AuditLog
        {
            UserId = actor?.Id ?? user?.FindFirstValue(ClaimTypes.NameIdentifier),
            UserEmail = actor?.Email ?? user?.Identity?.Name,
            Action = action,
            EntityType = entityType,
            EntityId = entityId?.ToString(),
            MetadataJson = json is { Length: > 1000 } ? json[..1000] : json,
        });
        await _db.SaveChangesAsync(ct);
    }
}
