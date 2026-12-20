using EvidenceIngest.Controllers;
using EvidenceIngest.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace EvidenceIngest.Tests.Controllers;

public sealed class RecordingsControllerTests
{
    [Fact]
    public async Task Register_ValidWorkerRequest_ReturnsCreatedAndPersists()
    {
        var fixture = new ControllerTestFixture();
        var request = new RegisterRequest("rec-001", "cam-m4g-12",
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            "s3://vault-alpha/rec-001.mp4");
        var controller = fixture.CreateRecordingsController(grants: "evidence.register");

        var result = await controller.Register(request);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status201Created, objectResult.StatusCode);
        var body = Assert.IsType<RegistrationResponse<RecordingResponse>>(objectResult.Value);
        Assert.Equal("rec-001", body.Record.RecordingId);
        Assert.NotEqual(Guid.Empty, body.Record.Id);
        Assert.False(body.WasDuplicated);
        var stored = await fixture.Store.GetRecordingAsync("tenant-alpha", "rec-001");
        Assert.NotNull(stored);
        Assert.Equal(body.Record.Id, stored!.Id);
        Assert.Equal(body.Record.SourceDeviceId, stored.SourceDeviceId);
    }

    [Fact]
    public async Task Get_CrossTenantRequest_ReturnsNotFound()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(new RecordingEntry(fixture.Uuid7Generator.NewGuid(), "tenant-alpha",
            "rec-002", "cam-c4-07", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://vault-alpha/rec-002.mp4", DateTimeOffset.UtcNow, "ingest-1"));
        var controller = fixture.CreateRecordingsController(
            actorId: "ingest-beta", tenantId: "tenant-beta", grants: "evidence.read");

        var result = await controller.Get("rec-002");

        ControllerTestFixture.AssertProblem(result, StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task Register_MissingCaller_ReturnsUnauthorized()
    {
        var fixture = new ControllerTestFixture();
        var controller = fixture.CreateAnonymousRecordingsController();

        var result = await controller.Register(
            new RegisterRequest("rec-1", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "s3://rec"));

        ControllerTestFixture.AssertProblem(result, StatusCodes.Status401Unauthorized);
        Assert.Empty(await fixture.Store.GetAuditForTenantAsync("tenant-alpha"));
    }

    [Fact]
    public async Task Register_MissingGrant_ReturnsForbidden()
    {
        var controller = new ControllerTestFixture().CreateRecordingsController();

        var result = await controller.Register(
            new RegisterRequest("rec-1", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "s3://rec"));

        ControllerTestFixture.AssertForbidden(result);
    }

    [Fact]
    public async Task Register_InvalidRequest_ReturnsBadRequest()
    {
        var controller = new ControllerTestFixture()
            .CreateRecordingsController(grants: "evidence.register");

        var missingFields = await controller.Register(new RegisterRequest("", "", "", ""));
        var invalidHash = await controller.Register(new RegisterRequest(
            "rec-1", "camera", "ABC", "s3://rec"));

        ControllerTestFixture.AssertProblem(missingFields, StatusCodes.Status400BadRequest);
        ControllerTestFixture.AssertProblem(invalidHash, StatusCodes.Status400BadRequest);
    }

    [Theory]
    [InlineData("", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "s3://rec")]
    [InlineData("rec-1", "", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "s3://rec")]
    [InlineData("rec-1", "camera", "", "s3://rec")]
    [InlineData("rec-1", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "")]
    public async Task Register_IndividualBlankField_ReturnsBadRequest(
        string recordingId, string sourceDeviceId, string sha256Hash, string storageUri)
    {
        var controller = new ControllerTestFixture()
            .CreateRecordingsController(grants: "evidence.register");

        var result = await controller.Register(
            new RegisterRequest(recordingId, sourceDeviceId, sha256Hash, storageUri));

        ControllerTestFixture.AssertProblem(result, StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task Register_HashConflict_ReturnsConflict()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(new RecordingEntry(fixture.Uuid7Generator.NewGuid(), "tenant-alpha",
            "rec-1", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://rec", DateTimeOffset.UtcNow, "worker"));
        var controller = fixture.CreateRecordingsController(grants: "evidence.register");

        var result = await controller.Register(new RegisterRequest(
            "rec-1", "camera", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "s3://rec"));

        ControllerTestFixture.AssertProblem(result, StatusCodes.Status409Conflict);
    }

    [Fact]
    public async Task Register_DuplicateRequest_ReturnsWasDuplicated()
    {
        var fixture = new ControllerTestFixture();
        var controller = fixture.CreateRecordingsController(grants: "evidence.register");
        var request = new RegisterRequest(
            "rec-dup", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "s3://rec");

        await controller.Register(request);
        var result = await controller.Register(request);

        var objectResult = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status201Created, objectResult.StatusCode);
        var body = Assert.IsType<RegistrationResponse<RecordingResponse>>(objectResult.Value);
        Assert.True(body.WasDuplicated);
        var auditEntries = await fixture.Store.GetAuditForTenantAsync("tenant-alpha");
        Assert.Equal("Allow", auditEntries[0].Outcome);
        Assert.Equal("Deny", auditEntries[^1].Outcome);
        Assert.Equal("duplicate", auditEntries[^1].Detail);
    }

    [Fact]
    public async Task Get_MissingCallerMissingGrantAndBlankId_ReturnsExpectedErrors()
    {
        var fixture = new ControllerTestFixture();
        var noCaller = fixture.CreateAnonymousRecordingsController();
        var missingGrant = fixture.CreateRecordingsController();
        var valid = fixture.CreateRecordingsController(grants: "evidence.read");

        ControllerTestFixture.AssertProblem(
            await noCaller.Get("rec-1"), StatusCodes.Status401Unauthorized);
        Assert.Empty(await fixture.Store.GetAuditForTenantAsync("tenant-alpha"));
        ControllerTestFixture.AssertForbidden(await missingGrant.Get("rec-1"));
        ControllerTestFixture.AssertProblem(
            await valid.Get(" "), StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task Get_ExistingRecording_ReturnsOk()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(new RecordingEntry(fixture.Uuid7Generator.NewGuid(), "tenant-alpha",
            "rec-ok", "camera", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://rec", DateTimeOffset.UtcNow, "worker"));
        var controller = fixture.CreateRecordingsController(grants: "evidence.read");

        var result = await controller.Get("rec-ok");

        var ok = Assert.IsType<OkObjectResult>(result);
        var response = Assert.IsType<RecordingResponse>(ok.Value);
        Assert.Equal("rec-ok", response.RecordingId);
        Assert.Equal("camera", response.SourceDeviceId);
    }

}
