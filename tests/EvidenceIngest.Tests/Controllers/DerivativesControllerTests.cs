using EvidenceIngest.Controllers;
using EvidenceIngest.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace EvidenceIngest.Tests.Controllers;

public sealed class DerivativesControllerTests
{
    [Fact]
    public async Task Register_UserIsDeniedEvenWithRegisterGrant()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(CreateRecording("rec-1"));
        var controller = fixture.CreateDerivativesController(
            actorType: "user", actorId: "officer-1", grants: "evidence.register");
        var request = CreateRequest("transcript");

        var result = await controller.Register("rec-1", request);

        ControllerTestFixture.AssertForbidden(result);
    }

    [Fact]
    public async Task Register_WorkerWithGrant_IsCreatedAndThenDuplicatedByDerivativeId()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(CreateRecording("rec-1"));
        var controller = fixture.CreateDerivativesController(grants: "evidence.register");
        var request = CreateRequest("transcript");

        var created = await controller.Register("rec-1", request);
        var retried = await controller.Register("rec-1", request with
        {
            StorageUri = "s3://different/storage.txt",
            SourceDeviceId = "device-2"
        });
        var conflict = await controller.Register("rec-1", request with
        {
            Sha256Hash = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc"
        });
        var otherDerivative = await controller.Register("rec-1", request with { DerivativeId = "derivative-2", Kind = "transcript" });
        var changedKindSameId = await controller.Register("rec-1", request with { Kind = "playable-clip" });

        var createdResult = Assert.IsType<ObjectResult>(created);
        Assert.Equal(StatusCodes.Status201Created, createdResult.StatusCode);
        var createdBody = Assert.IsType<RegistrationResponse<DerivativeResponse>>(createdResult.Value);
        Assert.NotEqual(Guid.Empty, createdBody.Record.Id);
        Assert.False(createdBody.WasDuplicated);
        Assert.True(((RegistrationResponse<DerivativeResponse>)((ObjectResult)retried).Value!).WasDuplicated);
        ControllerTestFixture.AssertProblem(conflict, StatusCodes.Status409Conflict);
        var otherResult = Assert.IsType<ObjectResult>(otherDerivative);
        Assert.Equal(StatusCodes.Status201Created, otherResult.StatusCode);
        Assert.True(((RegistrationResponse<DerivativeResponse>)((ObjectResult)changedKindSameId).Value!).WasDuplicated);
        var duplicateAudits = (await fixture.Store.GetAuditForTenantAsync("tenant-alpha"))
            .Where(entry => entry.Outcome == "Deny" && entry.Detail == "duplicate");
        Assert.Equal(2, duplicateAudits.Count());
    }

    [Fact]
    public async Task Register_BlacklistOverridesGrant()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(CreateRecording("rec-denied"));
        var controller = fixture.CreateDerivativesController(
            actorId: "ingest-denied", grants: "evidence.register");
        var request = new RegisterDerivativeRequest("derivative-denied", "playable-clip",
            "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
            "s3://vault/clip.mp4", "device-1");

        var result = await controller.Register("rec-denied", request);

        ControllerTestFixture.AssertForbidden(result);
    }

    [Fact]
    public async Task Register_BlacklistEntryInAnotherTenant_DoesNotDeny()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(new RecordingEntry(
            new Uuid7Generator().NewGuid(), "tenant-beta", "rec-denied", "camera",
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://rec", DateTimeOffset.UtcNow, "worker"));
        var controller = fixture.CreateDerivativesController(
            actorId: "ingest-denied", tenantId: "tenant-beta", grants: "evidence.register");

        var result = await controller.Register("rec-denied", CreateRequest("transcript"));

        Assert.IsType<ObjectResult>(result);
    }

    [Fact]
    public async Task Register_CrossTenantParent_ReturnsNotFound()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(CreateRecording("rec-alpha"));
        var controller = fixture.CreateDerivativesController(
            actorId: "ingest-beta", tenantId: "tenant-beta", grants: "evidence.register");
        var request = CreateRequest("transcript");

        var result = await controller.Register("rec-alpha", request);

        ControllerTestFixture.AssertProblem(result, StatusCodes.Status404NotFound);
    }

    [Fact]
    public async Task Register_MissingCallerAndWrongActorOrGrant_ReturnsExpectedErrors()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(CreateRecording("rec-1"));
        var request = CreateRequest("transcript");
        var noCaller = fixture.CreateAnonymousDerivativesController();
        var user = fixture.CreateDerivativesController(
            actorType: "user", actorId: "officer-1", grants: "evidence.register");
        var wrongGrant = fixture.CreateDerivativesController();

        ControllerTestFixture.AssertProblem(
            await noCaller.Register("rec-1", request), StatusCodes.Status401Unauthorized);
        Assert.Empty(await fixture.Store.GetAuditForTenantAsync("tenant-alpha"));
        ControllerTestFixture.AssertForbidden(await user.Register("rec-1", request));
        ControllerTestFixture.AssertForbidden(await wrongGrant.Register("rec-1", request));
    }

    [Fact]
    public async Task Register_InvalidRequestReturnsBadRequest()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(CreateRecording("rec-1"));
        var controller = fixture.CreateDerivativesController(grants: "evidence.register");

        var missingFields = await controller.Register("rec-1",
            new RegisterDerivativeRequest("", "", "", "", ""));
        var invalidKind = await controller.Register("rec-1",
            new RegisterDerivativeRequest("derivative-1", "invalid",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "s3://clip", "device"));
        var invalidHash = await controller.Register("rec-1",
            new RegisterDerivativeRequest("derivative-1", "transcript", "ABC", "s3://clip", "device"));

        ControllerTestFixture.AssertProblem(missingFields, StatusCodes.Status400BadRequest);
        ControllerTestFixture.AssertProblem(invalidKind, StatusCodes.Status400BadRequest);
        ControllerTestFixture.AssertProblem(invalidHash, StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task Register_IndividualBlankFieldsAndBlankRecordingId_ReturnBadRequest()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(CreateRecording("rec-1"));
        var controller = fixture.CreateDerivativesController(grants: "evidence.register");

        ControllerTestFixture.AssertProblem(await controller.Register(" ",
            new RegisterDerivativeRequest("derivative-1", "transcript",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "s3://clip", "device")),
            StatusCodes.Status400BadRequest);
        ControllerTestFixture.AssertProblem(await controller.Register("rec-1",
            new RegisterDerivativeRequest("", "transcript",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "s3://clip", "device")),
            StatusCodes.Status400BadRequest);
        ControllerTestFixture.AssertProblem(await controller.Register("rec-1",
            new RegisterDerivativeRequest("derivative-1", "transcript",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "", "device")),
            StatusCodes.Status400BadRequest);
        ControllerTestFixture.AssertProblem(await controller.Register("rec-1",
            new RegisterDerivativeRequest("derivative-1", "transcript",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "s3://clip", "")),
            StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task Register_HashConflictAndParentMissing_ReturnExpectedErrors()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RegisterRecordingAsync(CreateRecording("rec-1"));
        var controller = fixture.CreateDerivativesController(grants: "evidence.register");
        var first = CreateRequest("transcript");
        await controller.Register("rec-1", first);

        var conflict = await controller.Register("rec-1", first with
        {
            Sha256Hash = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc"
        });
        var missingParent = await controller.Register("rec-missing",
            new RegisterDerivativeRequest("derivative-2", "transcript",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "s3://clip", "device"));

        ControllerTestFixture.AssertProblem(conflict, StatusCodes.Status409Conflict);
        ControllerTestFixture.AssertProblem(missingParent, StatusCodes.Status404NotFound);
    }

    private static RecordingEntry CreateRecording(string recordingId) =>
        new(new Uuid7Generator().NewGuid(), "tenant-alpha", recordingId, "camera-1",
            "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
            "s3://vault/rec.mp4", DateTimeOffset.UtcNow, "worker-1");

    private static RegisterDerivativeRequest CreateRequest(string kind) =>
        new("derivative-1", kind, "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
            "s3://vault/transcript.txt", "device-1");

}
