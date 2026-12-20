namespace EvidenceIngest.Auditing;

public interface IAuditRecorder
{
    Task RecordAsync(CallerIdentity caller, string method, string action, string resourceId,
        string outcome, string? detail, CancellationToken cancellationToken = default);

    Task RecordAsync(string tenantId, string actorId, string actorType, string method, string action,
        string resourceId, string outcome, string? detail, CancellationToken cancellationToken = default);
}
