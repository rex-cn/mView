using System.Security.Claims;
using Microsoft.Extensions.Options;

namespace EvidenceIngest.Authentication;

public interface ISeededAuthenticationServer
{
    bool TryAuthenticate(string token, out ClaimsPrincipal? principal);
}

public sealed class SeededAuthenticationServer : ISeededAuthenticationServer
{
    private readonly IOptions<SeededAuthenticationOptions> _options;
    private readonly ILogger<SeededAuthenticationServer> _logger;

    public SeededAuthenticationServer(IOptions<SeededAuthenticationOptions> options, ILogger<SeededAuthenticationServer> logger)
    {
        _options = options;
        _logger = logger;
    }

    public bool TryAuthenticate(string token, out ClaimsPrincipal? principal)
    {
        var configured = _options.Value.Tokens.FirstOrDefault(t => StringComparer.Ordinal.Equals(t.Value, token));

        if (configured is null)
        {
            _logger.LogWarning("Seeded authentication denied for an unknown token");
            principal = null;
            return false;
        }

        var claims = new List<Claim>
        {
            new("actor_id", configured.ActorId),
            new("tenant_id", configured.TenantId),
            new("actor_type", configured.ActorType.ToLowerInvariant())
        };
        claims.AddRange(configured.Grants
            .Where(grant => !string.IsNullOrWhiteSpace(grant))
            .Select(grant => new Claim("grants", grant.Trim())));

        var identity = new ClaimsIdentity(claims, "Seeded");
        principal = new ClaimsPrincipal(identity);
        _logger.LogInformation("Seeded authentication allowed for actor {ActorId} in tenant {TenantId}", configured.ActorId, configured.TenantId);
        return true;
    }
}
