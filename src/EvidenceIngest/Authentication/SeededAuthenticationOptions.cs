namespace EvidenceIngest.Authentication;

public sealed class SeededAuthenticationOptions
{
    private List<SeededToken>? _tokens = [];

    public List<SeededToken> Tokens
    {
        get => _tokens ??= [];
        init => _tokens = value;
    }
}

public sealed class SeededToken
{
    public required string Value { get; init; }
    public required string ActorId { get; init; }
    public required string ActorType { get; init; }
    public required string TenantId { get; init; }
    public List<string> Grants { get; init; } = [];
}
