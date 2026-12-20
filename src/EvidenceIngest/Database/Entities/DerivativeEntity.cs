namespace EvidenceIngest.Database.Entities;

public sealed class DerivativeEntity
{
    public Guid Id { get; set; }
    public required string TenantId { get; set; }
    public required string RecordingId { get; set; }
    public required string DerivativeId { get; set; }
    public required string Kind { get; set; }
    public required string Sha256Hash { get; set; }
    public required string StorageUri { get; set; }
    public required string SourceDeviceId { get; set; }
    public DateTimeOffset RegisteredAtUtc { get; set; }
    public required string RegisteredBy { get; set; }
}
