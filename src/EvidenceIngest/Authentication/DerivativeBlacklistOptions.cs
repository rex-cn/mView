namespace EvidenceIngest.Authentication;

public sealed class DerivativeBlacklistOptions
{
    private List<DerivativeBlacklistEntry>? _entries = [];

    public List<DerivativeBlacklistEntry> Entries
    {
        get => _entries ??= [];
        init => _entries = value;
    }
}

public sealed class DerivativeBlacklistEntry
{
    public string TenantId { get; init; } = string.Empty;
    public string ActorId { get; init; } = string.Empty;
    public string RecordingId { get; init; } = string.Empty;
}
