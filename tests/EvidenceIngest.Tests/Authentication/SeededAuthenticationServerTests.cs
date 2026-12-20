using EvidenceIngest.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvidenceIngest.Tests.Authentication;

public sealed class SeededAuthenticationServerTests
{
    [Fact]
    public void TryAuthenticate_ConfiguredToken_ReturnsMappedClaims()
    {
        var server = CreateServer();

        var authenticated = server.TryAuthenticate("seed-worker-alpha", out var principal);

        Assert.True(authenticated);
        Assert.NotNull(principal);
        Assert.Equal("ingest-1", principal!.FindFirst("actor_id")?.Value);
        Assert.Equal("tenant-alpha", principal.FindFirst("tenant_id")?.Value);
        Assert.Equal("worker", principal.FindFirst("actor_type")?.Value);
        Assert.Contains(principal.FindAll("grants"), claim => claim.Value == "evidence.register");
    }

    [Fact]
    public void TryAuthenticate_UnknownToken_ReturnsNull()
    {
        var server = CreateServer();

        var authenticated = server.TryAuthenticate("Bearer worker:forged:tenant-alpha:evidence.register", out var principal);

        Assert.False(authenticated);
        Assert.Null(principal);
    }

    [Fact]
    public void TryAuthenticate_ConfiguredTokenWithEmptyOptionalGrant_ReturnsNoScope()
    {
        var options = Options.Create(new SeededAuthenticationOptions
        {
            Tokens =
            [
                new SeededToken
                {
                    Value = "seed-no-grants",
                    ActorId = "ingest-1",
                    ActorType = "worker",
                    TenantId = "tenant-alpha",
                    Grants = [""]
                }
            ]
        });
        var server = new SeededAuthenticationServer(options, NullLogger<SeededAuthenticationServer>.Instance);

        var authenticated = server.TryAuthenticate("seed-no-grants", out var principal);

        Assert.True(authenticated);
        Assert.Empty(principal!.FindAll("grants"));
    }

    private static SeededAuthenticationServer CreateServer()
    {
        var options = Options.Create(new SeededAuthenticationOptions
        {
            Tokens =
            [
                new SeededToken
                {
                    Value = "seed-worker-alpha",
                    ActorId = "ingest-1",
                    ActorType = "worker",
                    TenantId = "tenant-alpha",
                    Grants = ["evidence.register", "evidence.read"]
                }
            ]
        });
        return new SeededAuthenticationServer(options, NullLogger<SeededAuthenticationServer>.Instance);
    }
}
