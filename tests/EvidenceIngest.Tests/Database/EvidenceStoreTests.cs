using EvidenceIngest.Database;
using EvidenceIngest.Database.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EvidenceIngest.Tests.Database;

public sealed class EvidenceStoreTests
{
    [Fact]
    public void Model_StoreQueriesHaveSupportingIndexes()
    {
        var options = new DbContextOptionsBuilder<EvidenceDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        using var dbContext = new EvidenceDbContext(options);

        AssertHasIndex(dbContext.Model.FindEntityType(typeof(RecordingEntity)),
            nameof(RecordingEntity.TenantId), nameof(RecordingEntity.RecordingId));
        AssertHasIndex(dbContext.Model.FindEntityType(typeof(DerivativeEntity)),
            nameof(DerivativeEntity.TenantId), nameof(DerivativeEntity.RecordingId),
            nameof(DerivativeEntity.DerivativeId));
        AssertHasIndex(dbContext.Model.FindEntityType(typeof(AuditEntity)),
            nameof(AuditEntity.TenantId), nameof(AuditEntity.TimestampUtc), nameof(AuditEntity.Id));
    }

    [Fact]
    public async Task RegisterRecording_ExactRetry_IsDuplicatedAndConflictOnDifferentHash()
    {
        var store = EvidenceStoreTestFactory.Create();
        var recording = new RecordingEntry(new Uuid7Generator().NewGuid(), "tenant-alpha", "rec-idempotent", "camera-1",
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "s3://vault/rec.mp4",
            DateTimeOffset.UtcNow, "worker-1");

        var created = await store.RegisterRecordingAsync(recording);
        var retried = await store.RegisterRecordingAsync(recording);
        var conflict = await store.RegisterRecordingAsync(recording with
        {
            Sha256Hash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"
        });

        Assert.True(created.WasCreated);
        Assert.True(retried.WasDuplicated);
        Assert.True(conflict.HashConflict);
    }

    [Fact]
    public async Task ConcurrentIdenticalRegistrations_CreateOneRecording()
    {
        var store = EvidenceStoreTestFactory.Create();
        var recording = new RecordingEntry(new Uuid7Generator().NewGuid(), "tenant-alpha", "rec-concurrent",
            "camera-1", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://vault/rec.mp4", DateTimeOffset.UtcNow, "worker-1");

        var deliveries = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            store.RegisterRecordingAsync(recording)));

        Assert.Contains(deliveries, result => result.WasCreated);
        Assert.All(deliveries.Where(result => !result.WasCreated), result => Assert.True(result.WasDuplicated));
    }

    [Fact]
    public async Task ConcurrentRegistrationsWithDifferentSourceDevices_PreserveCreatorSourceDevice()
    {
        var store = EvidenceStoreTestFactory.Create();
        var recordings = Enumerable.Range(1, 20)
            .Select(deviceNumber => new RecordingEntry(
                new Uuid7Generator().NewGuid(),
                "tenant-alpha",
                "rec-concurrent-devices",
                $"camera-{deviceNumber}",
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                "s3://vault/rec.mp4",
                DateTimeOffset.UtcNow,
                "worker-1"))
            .ToArray();

        var deliveries = await Task.WhenAll(
            recordings.Select(async recording => new
            {
                SourceDeviceId = recording.SourceDeviceId,
                Result = await store.RegisterRecordingAsync(recording)
            }));

        var creator = Assert.Single(deliveries, delivery => delivery.Result.WasCreated);
        var stored = await store.GetRecordingAsync("tenant-alpha", "rec-concurrent-devices");
        Assert.NotNull(stored);
        Assert.Equal(creator.SourceDeviceId, stored!.SourceDeviceId);
        Assert.All(deliveries.Where(delivery => !delivery.Result.WasCreated),
            delivery => Assert.True(delivery.Result.WasDuplicated));
        Assert.All(deliveries, delivery => Assert.Equal(
            creator.SourceDeviceId, delivery.Result.Value!.SourceDeviceId));
    }

    [Fact]
    public async Task ConcurrentDerivativeRegistrationsWithDifferentSourceDevices_PreserveCreatorSourceDevice()
    {
        var store = EvidenceStoreTestFactory.Create();
        await store.RegisterRecordingAsync(new RecordingEntry(
            new Uuid7Generator().NewGuid(), "tenant-alpha", "rec-concurrent-devices", "camera",
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://vault/recording.mp4", DateTimeOffset.UtcNow, "worker-1"));
        var derivatives = Enumerable.Range(1, 20)
            .Select(deviceNumber => new DerivativeRecordEntry(
                new Uuid7Generator().NewGuid(),
                "tenant-alpha",
                "rec-concurrent-devices",
                "derivative-concurrent-devices",
                "transcript",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                "s3://vault/transcript.txt",
                $"camera-{deviceNumber}",
                DateTimeOffset.UtcNow,
                "worker-1"))
            .ToArray();

        var deliveries = await Task.WhenAll(
            derivatives.Select(async derivative => new
            {
                SourceDeviceId = derivative.SourceDeviceId,
                Result = await store.RegisterDerivativeAsync(derivative)
            }));

        var creator = Assert.Single(deliveries, delivery => delivery.Result.WasCreated);
        Assert.All(deliveries.Where(delivery => !delivery.Result.WasCreated),
            delivery => Assert.True(delivery.Result.WasDuplicated));
        Assert.All(deliveries, delivery => Assert.Equal(
            creator.SourceDeviceId, delivery.Result.Value!.SourceDeviceId));
        var stored = await store.RegisterDerivativeAsync(derivatives[0]);
        Assert.True(stored.WasDuplicated);
        Assert.Equal(creator.SourceDeviceId, stored.Value!.SourceDeviceId);
    }

    [Fact]
    public async Task GetAuditForTenant_ReturnsTenantScopedAudit()
    {
        var store = EvidenceStoreTestFactory.Create();
        await store.RecordAuditAsync(new AuditEntry(new Uuid7Generator().NewGuid(), DateTimeOffset.UtcNow,
            "tenant-alpha", "ingest-1", "worker", "POST", "evidence.register",
            "rec-audit", "Allow", null));
        await store.RecordAuditAsync(new AuditEntry(new Uuid7Generator().NewGuid(), DateTimeOffset.UtcNow,
            "tenant-beta", "ingest-beta", "worker", "POST", "evidence.register",
            "rec-audit", "Allow", null));

        var entries = await store.GetAuditForTenantAsync("tenant-alpha");

        Assert.All(entries, entry => Assert.Equal("tenant-alpha", entry.TenantId));
    }

    [Fact]
    public async Task GetAuditForTenant_EqualTimestamps_OrdersById()
    {
        var store = EvidenceStoreTestFactory.Create();
        var timestamp = DateTimeOffset.Parse("2025-01-01T00:00:00+00:00");
        var smallerId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var largerId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        await store.RecordAuditAsync(new AuditEntry(largerId, timestamp,
            "tenant-alpha", "ingest-1", "worker", "POST", "evidence.register",
            "recording-1", "Allow", null));
        await store.RecordAuditAsync(new AuditEntry(smallerId, timestamp,
            "tenant-alpha", "ingest-1", "worker", "POST", "evidence.register",
            "recording-2", "Allow", null));

        var entries = await store.GetAuditForTenantAsync("tenant-alpha");

        Assert.Equal([smallerId, largerId], entries.Select(entry => entry.Id));
    }

    [Fact]
    public async Task RegisterDerivative_AllStorePaths()
    {
        var store = EvidenceStoreTestFactory.Create();
        var missingParent = await store.RegisterDerivativeAsync(
            CreateDerivative("missing", "derivative-1"));
        Assert.True(missingParent.ParentNotFound);

        await store.RegisterRecordingAsync(new RecordingEntry(new Uuid7Generator().NewGuid(), "tenant-alpha",
            "rec-1", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://rec", DateTimeOffset.UtcNow, "worker"));
        var created = await store.RegisterDerivativeAsync(CreateDerivative("rec-1", "derivative-1"));
        var duplicate = await store.RegisterDerivativeAsync(CreateDerivative("rec-1", "derivative-1"));
        var conflict = await store.RegisterDerivativeAsync(CreateDerivative("rec-1", "derivative-1") with
        {
            Sha256Hash = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc"
        });

        Assert.True(created.WasCreated);
        Assert.True(duplicate.WasDuplicated);
        Assert.True(conflict.HashConflict);
    }

    [Fact]
    public async Task GetRecording_ExistingAndMissing_ReturnExpectedResults()
    {
        var store = EvidenceStoreTestFactory.Create();
        await store.RegisterRecordingAsync(new RecordingEntry(new Uuid7Generator().NewGuid(), "tenant-alpha",
            "rec-1", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://rec", DateTimeOffset.UtcNow, "worker"));

        var existing = await store.GetRecordingAsync("tenant-alpha", "rec-1");
        var missingTenant = await store.GetRecordingAsync("tenant-beta", "rec-1");

        Assert.NotNull(existing);
        Assert.Null(missingTenant);
    }

    [Fact]
    public async Task RegisterRecording_WithAuditEntry_PersistsEvidenceAndAuditTogether()
    {
        var store = EvidenceStoreTestFactory.Create();
        var auditEntry = new AuditEntry(new Uuid7Generator().NewGuid(), DateTimeOffset.UtcNow,
            "tenant-alpha", "worker-1", "worker", "POST", "evidence.register",
            "rec-audit", "Pending", null);
        var recording = new RecordingEntry(new Uuid7Generator().NewGuid(), "tenant-alpha",
            "rec-audit", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://rec", DateTimeOffset.UtcNow, "worker-1");

        var result = await store.RegisterRecordingAsync(recording, auditEntry);
        var entries = await store.GetAuditForTenantAsync("tenant-alpha");

        Assert.True(result.WasCreated);
        Assert.Contains(entries, entry =>
            entry.ResourceId == "rec-audit" &&
            entry.Action == "evidence.register" &&
            entry.Outcome == "Allow");
    }

    private static DerivativeRecordEntry CreateDerivative(string recordingId, string derivativeId) =>
        new(new Uuid7Generator().NewGuid(), "tenant-alpha", recordingId, derivativeId,
            "transcript", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
            "s3://derivative", "device", DateTimeOffset.UtcNow, "worker");

    private static void AssertHasIndex(Microsoft.EntityFrameworkCore.Metadata.IEntityType? entityType,
        params string[] propertyNames)
    {
        Assert.NotNull(entityType);
        Assert.Contains(entityType!.GetIndexes(), index =>
            index.Properties.Select(property => property.Name).SequenceEqual(propertyNames));
    }
}
