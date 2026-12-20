using EvidenceIngest.Authentication;
using Xunit;

namespace EvidenceIngest.Tests.Authentication;

public sealed class OptionsValidatorsTests
{
    [Fact]
    public void SeededAuthenticationOptions_ValidEntries_Succeeds()
    {
        var options = CreateAuthenticationOptions();

        var result = new SeededAuthenticationOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void SeededAuthenticationOptions_InvalidNestedEntry_Fails()
    {
        var options = new SeededAuthenticationOptions
        {
            Tokens =
            [
                new SeededToken
                {
                    Value = "token-1",
                    ActorId = " ",
                    ActorType = "worker",
                    TenantId = "tenant-alpha",
                    Grants = ["evidence.register"]
                }
            ]
        };

        var result = new SeededAuthenticationOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("Authentication:Tokens[0].ActorId is required.", result.Failures);
    }

    [Fact]
    public void SeededAuthenticationOptions_NullEntry_Fails()
    {
        var options = CreateAuthenticationOptions();
        options.Tokens.Add(null!);

        var result = new SeededAuthenticationOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("Authentication:Tokens[1] is required.", result.Failures);
    }

    [Fact]
    public void SeededAuthenticationOptions_DuplicateTokenValue_Fails()
    {
        var options = CreateAuthenticationOptions();
        options.Tokens.Add(new SeededToken
        {
            Value = options.Tokens[0].Value,
            ActorId = "actor-2",
            ActorType = "worker",
            TenantId = "tenant-alpha",
            Grants = []
        });

        var result = new SeededAuthenticationOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("Authentication:Tokens[1].Value must be unique.", result.Failures);
    }

    [Theory]
    [MemberData(nameof(InvalidGrants))]
    public void SeededAuthenticationOptions_MissingGrants_Fails(List<string>? grants)
    {
        var options = new SeededAuthenticationOptions
        {
            Tokens =
            [
                new SeededToken
                {
                    Value = "token-1",
                    ActorId = "actor-1",
                    ActorType = "worker",
                    TenantId = "tenant-alpha",
                    Grants = grants!
                }
            ]
        };

        var result = new SeededAuthenticationOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("Authentication:Tokens[0].Grants must contain at least one grant.", result.Failures);
    }

    [Fact]
    public void DerivativeBlacklistOptions_ValidEntries_Succeeds()
    {
        var options = CreateBlacklistOptions();

        var result = new DerivativeBlacklistOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void DerivativeBlacklistOptions_NullEntries_NormalizesToEmptyAndSucceeds()
    {
        var options = new DerivativeBlacklistOptions
        {
            Entries = null!
        };

        var result = new DerivativeBlacklistOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded);
        Assert.NotNull(options.Entries);
        Assert.Empty(options.Entries);
        options.Entries.Add(new DerivativeBlacklistEntry
        {
            TenantId = "tenant-alpha",
            ActorId = "actor-1",
            RecordingId = "recording-1"
        });
        Assert.Single(options.Entries);
    }

    [Fact]
    public void DerivativeBlacklistOptions_InvalidNestedEntry_Fails()
    {
        var options = new DerivativeBlacklistOptions
        {
            Entries =
            [
                new DerivativeBlacklistEntry
                {
                    TenantId = "",
                    ActorId = "actor-1",
                    RecordingId = "recording-1"
                }
            ]
        };

        var result = new DerivativeBlacklistOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("DerivativeBlacklist:Entries[0].TenantId is required.", result.Failures);
    }

    [Fact]
    public void DerivativeBlacklistOptions_NullEntry_Fails()
    {
        var options = CreateBlacklistOptions();
        options.Entries.Add(null!);

        var result = new DerivativeBlacklistOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains("DerivativeBlacklist:Entries[1] is required.", result.Failures);
    }

    [Fact]
    public void DerivativeBlacklistOptions_DuplicateEntry_Fails()
    {
        var options = CreateBlacklistOptions();
        options.Entries.Add(new DerivativeBlacklistEntry
        {
            TenantId = "tenant-alpha",
            ActorId = "actor-1",
            RecordingId = "recording-1"
        });

        var result = new DerivativeBlacklistOptionsValidator().Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(
            "DerivativeBlacklist:Entries[1] duplicates an earlier tenant, actor, and recording combination.",
            result.Failures);
    }

    private static SeededAuthenticationOptions CreateAuthenticationOptions() =>
        new()
        {
            Tokens =
            [
                new SeededToken
                {
                    Value = "token-1",
                    ActorId = "actor-1",
                    ActorType = "worker",
                    TenantId = "tenant-alpha",
                    Grants = ["evidence.register"]
                }
            ]
        };

    private static DerivativeBlacklistOptions CreateBlacklistOptions() =>
        new()
        {
            Entries =
            [
                new DerivativeBlacklistEntry
                {
                    TenantId = "tenant-alpha",
                    ActorId = "actor-1",
                    RecordingId = "recording-1"
                }
            ]
        };

    public static TheoryData<List<string>?> InvalidGrants =>
        new()
        {
            null,
            new List<string>(),
            new List<string> { "", " " }
        };
}
