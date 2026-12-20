namespace EvidenceIngest.Database.Entities;

public sealed class AuditEntity
{
    public Guid Id { get; set; }
    public required string TenantId { get; set; }
    public required string ActorId { get; set; }
    public required string ActorType { get; set; }
    public required string Method { get; set; }
    public required string Action { get; set; }
    public required string ResourceId { get; set; }
    public required string Outcome { get; set; }
    public string? Detail { get; set; }
    public DateTimeOffset TimestampUtc { get; set; }
}
