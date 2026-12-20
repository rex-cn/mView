using EvidenceIngest.Database;

namespace EvidenceIngest.Auditing;

public sealed class AuditRecorder : IAuditRecorder
{
    private readonly IEvidenceStore _store;
    private readonly IUuid7Generator _uuid7Generator;

    public AuditRecorder(IEvidenceStore store, IUuid7Generator uuid7Generator)
    {
        _store = store;
        _uuid7Generator = uuid7Generator;
    }

    public Task RecordAsync(CallerIdentity caller, string method, string action, string resourceId,
        string outcome, string? detail, CancellationToken cancellationToken = default)
    {
        return RecordAsync(caller.TenantId, caller.ActorId, caller.ActorType, method, action,
            resourceId, outcome, detail, cancellationToken);
    }

    public Task RecordAsync(string tenantId, string actorId, string actorType, string method, string action,
        string resourceId, string outcome, string? detail, CancellationToken cancellationToken = default)
    {
        return _store.RecordAuditAsync(new AuditEntry(_uuid7Generator.NewGuid(), DateTimeOffset.UtcNow,
            tenantId, actorId, actorType, method, action, resourceId, outcome, detail), cancellationToken);
    }
}
