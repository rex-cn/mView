namespace EvidenceIngest.Database;

public interface IUuid7Generator
{
    Guid NewGuid();
}

public sealed class Uuid7Generator : IUuid7Generator
{
    public Guid NewGuid() => UUIDNext.Uuid.NewSequential();
}
