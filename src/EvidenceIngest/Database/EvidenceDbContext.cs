using EvidenceIngest.Database.Entities;
using Microsoft.EntityFrameworkCore;

namespace EvidenceIngest.Database;

public interface IEvidenceDbContext
{
    DbSet<RecordingEntity> Recordings { get; }
    DbSet<DerivativeEntity> Derivatives { get; }
    DbSet<AuditEntity> AuditEntries { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed class EvidenceDbContext : DbContext, IEvidenceDbContext
{
    public EvidenceDbContext(DbContextOptions<EvidenceDbContext> options)
        : base(options)
    {
    }

    public DbSet<RecordingEntity> Recordings => Set<RecordingEntity>();
    public DbSet<DerivativeEntity> Derivatives => Set<DerivativeEntity>();
    public DbSet<AuditEntity> AuditEntries => Set<AuditEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RecordingEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.TenantId, e.RecordingId }).IsUnique();
            entity.Property(e => e.TenantId).IsRequired();
            entity.Property(e => e.RecordingId).IsRequired();
        });

        modelBuilder.Entity<DerivativeEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.TenantId, e.RecordingId, e.DerivativeId }).IsUnique();
        });

        modelBuilder.Entity<AuditEntity>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.TenantId, e.TimestampUtc, e.Id });
        });
    }
}
