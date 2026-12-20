using EvidenceIngest.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace EvidenceIngest.Database;

public sealed record RegistrationResult<T>(
    T? Value,
    bool WasCreated,
    bool WasDuplicated,
    bool HashConflict,
    bool ParentNotFound = false);

public interface IEvidenceStore
{
    Task<RegistrationResult<RecordingEntry>> RegisterRecordingAsync(RecordingEntry record, CancellationToken cancellationToken = default);
    Task<RegistrationResult<RecordingEntry>> RegisterRecordingAsync(RecordingEntry record, AuditEntry auditEntry, CancellationToken cancellationToken = default);
    Task<RecordingEntry?> GetRecordingAsync(string tenantId, string recordingId, CancellationToken cancellationToken = default);
    Task<RegistrationResult<DerivativeRecordEntry>> RegisterDerivativeAsync(DerivativeRecordEntry record, CancellationToken cancellationToken = default);
    Task<RegistrationResult<DerivativeRecordEntry>> RegisterDerivativeAsync(DerivativeRecordEntry record, AuditEntry auditEntry, CancellationToken cancellationToken = default);
    Task RecordAuditAsync(AuditEntry entry, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AuditEntry>> GetAuditForTenantAsync(string tenantId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AuditEntry>> RecordAuditAndGetForTenantAsync(AuditEntry entry, string tenantId, CancellationToken cancellationToken = default);
}

public sealed class EvidenceStore : IEvidenceStore
{
    private readonly IEvidenceDbContext _dbContext;
    private readonly IUuid7Generator _uuid7Generator;
    private readonly ILogger<EvidenceStore> _logger;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public EvidenceStore(IEvidenceDbContext dbContext, IUuid7Generator uuid7Generator, ILogger<EvidenceStore> logger)
    {
        _dbContext = dbContext;
        _uuid7Generator = uuid7Generator;
        _logger = logger;
    }


    public async Task<RegistrationResult<RecordingEntry>> RegisterRecordingAsync(RecordingEntry record, CancellationToken cancellationToken = default)
    {
        return await RegisterRecordingCoreAsync(record, null, cancellationToken);
    }

    public async Task<RegistrationResult<RecordingEntry>> RegisterRecordingAsync(RecordingEntry record, AuditEntry auditEntry, CancellationToken cancellationToken = default)
    {
        return await RegisterRecordingCoreAsync(record, auditEntry, cancellationToken);
    }

    private async Task<RegistrationResult<RecordingEntry>> RegisterRecordingCoreAsync(RecordingEntry record, AuditEntry? auditEntry, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var existing = await _dbContext.Recordings.FirstOrDefaultAsync(r =>
                r.TenantId == record.TenantId &&
                r.RecordingId == record.RecordingId,
                cancellationToken);

            if (existing is not null)
            {
                if (!StringComparer.Ordinal.Equals(existing.Sha256Hash, record.Sha256Hash))
                {
                    _logger.LogWarning("Recording hash conflict for tenant {TenantId}, recording {RecordingId}",
                        record.TenantId, record.RecordingId);
                    if (auditEntry is not null)
                    {
                        AddAuditEntry(auditEntry with { Outcome = "Deny", Detail = "hash-conflict" });
                        await _dbContext.SaveChangesAsync(cancellationToken);
                    }
                    return new RegistrationResult<RecordingEntry>(null, false, false, true);
                }

                _logger.LogInformation("Recording duplicate for tenant {TenantId}, recording {RecordingId}",
                    record.TenantId, record.RecordingId);
                if (auditEntry is not null)
                {
                    AddAuditEntry(auditEntry with { Outcome = "Deny", Detail = "duplicate" });
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }
                return new RegistrationResult<RecordingEntry>(ToRecording(existing), false, true, false);
            }

            var entity = new RecordingEntity
            {
                Id = _uuid7Generator.NewGuid(),
                TenantId = record.TenantId,
                RecordingId = record.RecordingId,
                SourceDeviceId = record.SourceDeviceId,
                Sha256Hash = record.Sha256Hash,
                StorageUri = record.StorageUri,
                RegisteredAtUtc = record.RegisteredAtUtc,
                RegisteredBy = record.RegisteredBy
            };

            _dbContext.Recordings.Add(entity);
            if (auditEntry is not null)
            {
                AddAuditEntry(auditEntry with { Outcome = "Allow", Detail = null });
            }
            await _dbContext.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Recording created for tenant {TenantId}, recording {RecordingId}",
                record.TenantId, record.RecordingId);
            return new RegistrationResult<RecordingEntry>(ToRecording(entity), true, false, false);
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<RecordingEntry?> GetRecordingAsync(string tenantId, string recordingId, CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var entity = await _dbContext.Recordings
                .AsNoTracking()
                .FirstOrDefaultAsync(r =>
                    r.TenantId == tenantId &&
                    r.RecordingId == recordingId,
                    cancellationToken);
            if (entity is null)
            {
                _logger.LogInformation("Recording read miss for tenant {TenantId}, recording {RecordingId}",
                    tenantId, recordingId);
                return null;
            }

            _logger.LogInformation("Recording read allowed for tenant {TenantId}, recording {RecordingId}",
                tenantId, recordingId);
            return ToRecording(entity);
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<RegistrationResult<DerivativeRecordEntry>> RegisterDerivativeAsync(DerivativeRecordEntry record, CancellationToken cancellationToken = default)
    {
        return await RegisterDerivativeCoreAsync(record, null, cancellationToken);
    }

    public async Task<RegistrationResult<DerivativeRecordEntry>> RegisterDerivativeAsync(DerivativeRecordEntry record, AuditEntry auditEntry, CancellationToken cancellationToken = default)
    {
        return await RegisterDerivativeCoreAsync(record, auditEntry, cancellationToken);
    }

    private async Task<RegistrationResult<DerivativeRecordEntry>> RegisterDerivativeCoreAsync(DerivativeRecordEntry record, AuditEntry? auditEntry, CancellationToken cancellationToken)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var parentExists = await _dbContext.Recordings.AnyAsync(r =>
                r.TenantId == record.TenantId &&
                r.RecordingId == record.RecordingId,
                cancellationToken);
            if (!parentExists)
            {
                _logger.LogWarning("Derivative rejected for tenant {TenantId}, recording {RecordingId}: parent not found",
                    record.TenantId, record.RecordingId);
                if (auditEntry is not null)
                {
                    AddAuditEntry(auditEntry with { Outcome = "Deny", Detail = "resource-not-found" });
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }
                return new RegistrationResult<DerivativeRecordEntry>(null, false, false, false, true);
            }

            var existing = await _dbContext.Derivatives.FirstOrDefaultAsync(d =>
                d.TenantId == record.TenantId &&
                d.RecordingId == record.RecordingId &&
                d.DerivativeId == record.DerivativeId,
                cancellationToken);

            if (existing is not null)
            {
                if (!StringComparer.Ordinal.Equals(existing.Sha256Hash, record.Sha256Hash))
                {
                    _logger.LogWarning("Derivative hash conflict for tenant {TenantId}, recording {RecordingId}, derivative {DerivativeId}",
                        record.TenantId, record.RecordingId, record.DerivativeId);
                    if (auditEntry is not null)
                    {
                        AddAuditEntry(auditEntry with { Outcome = "Deny", Detail = "hash-conflict" });
                        await _dbContext.SaveChangesAsync(cancellationToken);
                    }
                    return new RegistrationResult<DerivativeRecordEntry>(null, false, false, true);
                }

                _logger.LogInformation("Derivative duplicate for tenant {TenantId}, recording {RecordingId}, derivative {DerivativeId}",
                    record.TenantId, record.RecordingId, record.DerivativeId);
                if (auditEntry is not null)
                {
                    AddAuditEntry(auditEntry with { Outcome = "Deny", Detail = "duplicate" });
                    await _dbContext.SaveChangesAsync(cancellationToken);
                }
                return new RegistrationResult<DerivativeRecordEntry>(ToDerivative(existing), false, true, false);
            }

            var entity = new DerivativeEntity
            {
                Id = _uuid7Generator.NewGuid(),
                TenantId = record.TenantId,
                RecordingId = record.RecordingId,
                DerivativeId = record.DerivativeId,
                Kind = record.Kind,
                Sha256Hash = record.Sha256Hash,
                StorageUri = record.StorageUri,
                SourceDeviceId = record.SourceDeviceId,
                RegisteredAtUtc = record.RegisteredAtUtc,
                RegisteredBy = record.RegisteredBy
            };

            _dbContext.Derivatives.Add(entity);
            if (auditEntry is not null)
            {
                AddAuditEntry(auditEntry with { Outcome = "Allow", Detail = null });
            }
            await _dbContext.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Derivative created for tenant {TenantId}, recording {RecordingId}, derivative {DerivativeId}",
                record.TenantId, record.RecordingId, record.DerivativeId);
            return new RegistrationResult<DerivativeRecordEntry>(ToDerivative(entity), true, false, false);
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task RecordAuditAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            _dbContext.AuditEntries.Add(new AuditEntity
            {
                Id = entry.Id,
                TenantId = entry.TenantId,
                ActorId = entry.ActorId,
                ActorType = entry.ActorType,
                Method = entry.Method,
                Action = entry.Action,
                ResourceId = entry.ResourceId,
                Outcome = entry.Outcome,
                Detail = entry.Detail,
                TimestampUtc = entry.TimestampUtc
            });
            await _dbContext.SaveChangesAsync(cancellationToken);
            _logger.LogInformation("Audit entry recorded for tenant {TenantId}, actor {ActorId}, action {Action}, outcome {Outcome}",
                entry.TenantId, entry.ActorId, entry.Action, entry.Outcome);
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<IReadOnlyList<AuditEntry>> GetAuditForTenantAsync(
        string tenantId, CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var entries = await _dbContext.AuditEntries
                .AsNoTracking()
                .Where(entry => entry.TenantId == tenantId)
                .OrderBy(entry => entry.TimestampUtc)
                .ThenBy(entry => entry.Id)
                .ToListAsync(cancellationToken);
            _logger.LogInformation("Audit entries read for tenant {TenantId}, count={EntryCount}",
                tenantId, entries.Count);
            return [.. entries.Select(ToAudit)];
        }
        finally
        {
            Gate.Release();
        }
    }

    public async Task<IReadOnlyList<AuditEntry>> RecordAuditAndGetForTenantAsync(AuditEntry entry, string tenantId, CancellationToken cancellationToken = default)
    {
        await Gate.WaitAsync(cancellationToken);
        try
        {
            AddAuditEntry(entry);
            await _dbContext.SaveChangesAsync(cancellationToken);

            var entries = await _dbContext.AuditEntries
                .AsNoTracking()
                .Where(audit => audit.TenantId == tenantId)
                .OrderBy(audit => audit.TimestampUtc)
                .ThenBy(audit => audit.Id)
                .ToListAsync(cancellationToken);
            _logger.LogInformation("Audit entries read for tenant {TenantId}, count={EntryCount}",
                tenantId, entries.Count);
            return [.. entries.Select(ToAudit)];
        }
        finally
        {
            Gate.Release();
        }
    }

    private void AddAuditEntry(AuditEntry entry)
    {
        _dbContext.AuditEntries.Add(new AuditEntity
        {
            Id = entry.Id,
            TenantId = entry.TenantId,
            ActorId = entry.ActorId,
            ActorType = entry.ActorType,
            Method = entry.Method,
            Action = entry.Action,
            ResourceId = entry.ResourceId,
            Outcome = entry.Outcome,
            Detail = entry.Detail,
            TimestampUtc = entry.TimestampUtc
        });
    }

    private static RecordingEntry ToRecording(RecordingEntity entity) =>
        new(entity.Id, entity.TenantId, entity.RecordingId, entity.SourceDeviceId, entity.Sha256Hash,
            entity.StorageUri, entity.RegisteredAtUtc, entity.RegisteredBy);

    private static DerivativeRecordEntry ToDerivative(DerivativeEntity entity) =>
        new(entity.Id, entity.TenantId, entity.RecordingId, entity.DerivativeId,
            entity.Kind, entity.Sha256Hash, entity.StorageUri,
            entity.SourceDeviceId,
            entity.RegisteredAtUtc, entity.RegisteredBy);

    private static AuditEntry ToAudit(AuditEntity entity) =>
        new(entity.Id, entity.TimestampUtc, entity.TenantId, entity.ActorId, entity.ActorType,
            entity.Method, entity.Action, entity.ResourceId, entity.Outcome, entity.Detail);
}
