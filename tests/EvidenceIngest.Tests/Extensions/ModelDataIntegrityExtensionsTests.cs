using EvidenceIngest.Extensions;
using Xunit;

namespace EvidenceIngest.Tests.Extensions;

public sealed class ModelDataIntegrityExtensionsTests
{
    private const string ValidHash =
        "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public void Recording_ValidModel_PassesDataIntegrityValidation()
    {
        var request = new RegisterRequest("recording-1", "device-1", ValidHash, "s3://vault/recording");

        var isValid = request.HasDataIntegrity(out var error);

        Assert.True(isValid);
        Assert.Empty(error);
    }

    [Theory]
    [InlineData("", "device-1", ValidHash, "s3://vault/recording")]
    [InlineData("recording-1", "", ValidHash, "s3://vault/recording")]
    [InlineData("recording-1", "device-1", "", "s3://vault/recording")]
    [InlineData("recording-1", "device-1", ValidHash, "")]
    public void Recording_MissingField_FailsDataIntegrityValidation(
        string recordingId, string sourceDeviceId, string sha256Hash, string storageUri)
    {
        var request = new RegisterRequest(recordingId, sourceDeviceId, sha256Hash, storageUri);

        var isValid = request.HasDataIntegrity(out var error);

        Assert.False(isValid);
        Assert.Equal("All recording fields are required.", error);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public void Recording_InvalidHash_FailsDataIntegrityValidation(string hash)
    {
        var request = new RegisterRequest("recording-1", "device-1", hash, "s3://vault/recording");

        var isValid = request.HasDataIntegrity(out var error);

        Assert.False(isValid);
        Assert.Equal("Sha256Hash must contain exactly 64 lowercase hexadecimal characters.", error);
    }

    [Fact]
    public void Derivative_ValidModel_PassesDataIntegrityValidation()
    {
        var request = new RegisterDerivativeRequest(
            "derivative-1", "transcript", ValidHash, "s3://vault/transcript", "device-1");

        var isValid = request.HasDataIntegrity(out var error);

        Assert.True(isValid);
        Assert.Empty(error);
    }

    [Theory]
    [InlineData("", "transcript", ValidHash, "s3://vault/transcript", "device-1")]
    [InlineData("derivative-1", "", ValidHash, "s3://vault/transcript", "device-1")]
    [InlineData("derivative-1", "transcript", "", "s3://vault/transcript", "device-1")]
    [InlineData("derivative-1", "transcript", ValidHash, "", "device-1")]
    [InlineData("derivative-1", "transcript", ValidHash, "s3://vault/transcript", "")]
    public void Derivative_MissingField_FailsDataIntegrityValidation(string derivativeId,
        string kind, string hash, string storageUri, string sourceDeviceId)
    {
        var request = new RegisterDerivativeRequest(
            derivativeId, kind, hash, storageUri, sourceDeviceId);

        var isValid = request.HasDataIntegrity(out var error);

        Assert.False(isValid);
        Assert.Equal("All derivative fields are required.", error);
    }

    [Fact]
    public void Derivative_InvalidKind_FailsDataIntegrityValidation()
    {
        var request = new RegisterDerivativeRequest(
            "derivative-1", "summary", ValidHash, "s3://vault/summary", "device-1");

        var isValid = request.HasDataIntegrity(out var error);

        Assert.False(isValid);
        Assert.Equal("Kind must be transcript or playable-clip.", error);
    }

    [Fact]
    public void Derivative_InvalidHash_FailsDataIntegrityValidation()
    {
        var request = new RegisterDerivativeRequest(
            "derivative-1", "transcript", "invalid", "s3://vault/transcript", "device-1");

        var isValid = request.HasDataIntegrity(out var error);

        Assert.False(isValid);
        Assert.Equal("Sha256Hash must contain exactly 64 lowercase hexadecimal characters.", error);
    }
}
