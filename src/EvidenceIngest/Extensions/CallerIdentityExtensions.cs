using System.Security.Claims;

namespace EvidenceIngest.Extensions;

public static class CallerIdentityExtensions
{
    public static CallerIdentity? GetCallerIdentity(this ClaimsPrincipal principal)
    {
        var tenantId = principal.FindFirstValue("tenant_id");
        var actorId = principal.FindFirstValue("actor_id");
        var actorType = principal.FindFirstValue("actor_type");
        if (string.IsNullOrWhiteSpace(tenantId) ||
            string.IsNullOrWhiteSpace(actorId) ||
            string.IsNullOrWhiteSpace(actorType))
        {
            return null;
        }

        var grants = principal.FindAll("grants")
            .SelectMany(claim => claim.Value.Split(
                new[] { ',', ' ' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new CallerIdentity(actorId.Trim(), actorType.Trim().ToLowerInvariant(), tenantId.Trim(), grants);
    }
}
