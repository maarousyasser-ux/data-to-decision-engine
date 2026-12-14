namespace DataToDecision.Web.Models.Entities;

/// <summary>Sensitive operation. No password, token or data row is ever stored here.</summary>
public class AuditLog
{
    public int Id { get; set; }
    public string? UserId { get; set; }
    public string? UserEmail { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public string? MetadataJson { get; set; }
}
