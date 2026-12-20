using System.ComponentModel.DataAnnotations;

namespace EvidenceIngest;

public sealed record RecordingEntry(Guid Id, string TenantId, string RecordingId, string SourceDeviceId,
    string Sha256Hash, string StorageUri, DateTimeOffset RegisteredAtUtc, string RegisteredBy);

public sealed record AuditEntry(Guid Id, DateTimeOffset TimestampUtc, string TenantId, string ActorId,
    string ActorType, string Method, string Action, string ResourceId, string Outcome, string? Detail);

public sealed record DerivativeRecordEntry(Guid Id, string TenantId, string RecordingId, string DerivativeId,
    string Kind, string Sha256Hash, string StorageUri, string SourceDeviceId, DateTimeOffset RegisteredAtUtc, string RegisteredBy);

public sealed record RegisterRequest([Required] string RecordingId,
    [Required] string SourceDeviceId, [Required, RegularExpression(@"^[0-9a-f]{64}$")] string Sha256Hash,
    [Required] string StorageUri);

public sealed record CallerIdentity(string ActorId, string ActorType, string TenantId, IReadOnlySet<string> Grants);

public sealed record RegisterDerivativeRequest([Required] string DerivativeId,
    [Required, RegularExpression(@"^(transcript|playable-clip)$")] string Kind,
    [Required, RegularExpression(@"^[0-9a-f]{64}$")] string Sha256Hash, [Required] string StorageUri, [Required] string SourceDeviceId);

public interface IRecording { }

public sealed record RegistrationResponse<T>(T Record, bool WasDuplicated) where T : IRecording;

public sealed record RecordingResponse(Guid Id, string RecordingId, string SourceDeviceId, string Sha256Hash,
    string StorageUri, DateTimeOffset RegisteredAtUtc, string RegisteredBy) : IRecording;

public sealed record DerivativeResponse(Guid Id, string RecordingId, string DerivativeId, string Kind,
    string Sha256Hash, string StorageUri, string SourceDeviceId, DateTimeOffset RegisteredAtUtc, string RegisteredBy) : IRecording;

public sealed record AuditResponse(Guid Id, DateTimeOffset TimestampUtc, string TenantId, string ActorId,
    string ActorType, string Method, string Action, string ResourceId, string Outcome, string? Detail);
