using EvidenceIngest.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace EvidenceIngest.Tests.Controllers;

public sealed class AuditControllerTests
{
    [Fact]
    public async Task Get_AuditGrantAndTenantScope_ReturnsTenantAudit()
    {
        var fixture = new ControllerTestFixture();
        await fixture.Store.RecordAuditAsync(new AuditEntry(fixture.Uuid7Generator.NewGuid(), DateTimeOffset.UtcNow,
            "tenant-alpha", "ingest-1", "worker", "POST", "evidence.register", "rec-audit", "Allow", null));
        await fixture.Store.RecordAuditAsync(new AuditEntry(fixture.Uuid7Generator.NewGuid(), DateTimeOffset.UtcNow,
            "tenant-beta", "ingest-beta", "worker", "POST", "evidence.register", "rec-audit", "Allow", null));
        var controller = fixture.CreateAuditController(grants: "audit.read");

        var result = await controller.Get();

        var ok = Assert.IsType<OkObjectResult>(result);
        var entries = Assert.IsAssignableFrom<IEnumerable<AuditResponse>>(ok.Value).ToList();
        Assert.All(entries, entry => Assert.Equal("tenant-alpha", entry.TenantId));
        Assert.Contains(entries, entry => entry.Action == "audit.read" && entry.Outcome == "Allow");
    }

    [Fact]
    public async Task Get_MissingAuditGrant_ReturnsForbidden()
    {
        var controller = new ControllerTestFixture()
            .CreateAuditController(actorId: "officer-1");

        var result = await controller.Get();

        ControllerTestFixture.AssertForbidden(result);
    }

    [Fact]
    public async Task Get_MissingCaller_ReturnsUnauthorized()
    {
        var fixture = new ControllerTestFixture();
        var controller = fixture.CreateAnonymousAuditController();

        var result = await controller.Get();

        ControllerTestFixture.AssertProblem(result, StatusCodes.Status401Unauthorized);
        Assert.Empty(await fixture.Store.GetAuditForTenantAsync("tenant-alpha"));
    }
}
