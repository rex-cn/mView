using System.Security.Claims;
using EvidenceIngest.Extensions;
using Xunit;

namespace EvidenceIngest.Tests.Extensions;

public sealed class CallerIdentityExtensionsTests
{
    [Theory]
    [InlineData("tenant_id")]
    [InlineData("actor_id")]
    [InlineData("actor_type")]
    public void GetCallerIdentity_MissingRequiredClaim_ReturnsNull(string missingClaim)
    {
        var claims = new[]
        {
            new Claim("tenant_id", "tenant-alpha"),
            new Claim("actor_id", "worker-1"),
            new Claim("actor_type", "worker")
        }.Where(claim => claim.Type != missingClaim).ToArray();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims));

        var caller = principal.GetCallerIdentity();

        Assert.Null(caller);
    }

    [Fact]
    public void GetCallerIdentity_ScopeAndGrantsClaims_MapsCombinedGrants()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("tenant_id", "tenant-alpha"),
                new Claim("actor_id", "worker-1"),
                new Claim("actor_type", "worker"),
                new Claim("grants", "evidence.read,evidence.register"),
                new Claim("grants", "audit.read")
            ],
            "Seeded"));

        var caller = principal.GetCallerIdentity();

        Assert.NotNull(caller);
        Assert.Equal(3, caller!.Grants.Count);
        Assert.Contains("evidence.read", caller.Grants);
        Assert.Contains("evidence.register", caller.Grants);
        Assert.Contains("audit.read", caller.Grants);
    }
}
