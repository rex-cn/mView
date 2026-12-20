using System.Security.Claims;
using EvidenceIngest.Auditing;
using EvidenceIngest.Authentication;
using EvidenceIngest.Controllers;
using EvidenceIngest.Database;
using EvidenceIngest.Tests.Database;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace EvidenceIngest.Tests.Controllers;

public sealed class ControllerTestFixture
{
    public ControllerTestFixture()
    {
        Store = EvidenceStoreTestFactory.Create();
        Uuid7Generator = new Uuid7Generator();
        AuditRecorder = new AuditRecorder(Store, Uuid7Generator);
    }

    public EvidenceStore Store { get; }
    public IUuid7Generator Uuid7Generator { get; }
    public IAuditRecorder AuditRecorder { get; }

    public RecordingsController CreateRecordingsController(
        string actorType = "worker",
        string actorId = "ingest-1",
        string tenantId = "tenant-alpha",
        params string[] grants)
    {
        return new RecordingsController(Store, Uuid7Generator, AuditRecorder,
            NullLogger<RecordingsController>.Instance)
        {
            ControllerContext = CreateControllerContext(actorType, actorId, tenantId, grants)
        };
    }

    public DerivativesController CreateDerivativesController(
        string actorType = "worker",
        string actorId = "ingest-1",
        string tenantId = "tenant-alpha",
        params string[] grants)
    {
        var blacklist = Options.Create(new DerivativeBlacklistOptions
        {
            Entries =
            [
                new DerivativeBlacklistEntry
                {
                    TenantId = "tenant-alpha",
                    ActorId = "ingest-denied",
                    RecordingId = "rec-denied"
                }
            ]
        });

        return new DerivativesController(Store, Uuid7Generator, blacklist, AuditRecorder,
            NullLogger<DerivativesController>.Instance)
        {
            ControllerContext = CreateControllerContext(actorType, actorId, tenantId, grants)
        };
    }

    public AuditController CreateAuditController(string actorType = "user", string actorId = "auditor-1",
        string tenantId = "tenant-alpha", params string[] grants)
    {
        return new AuditController(Store, Uuid7Generator, AuditRecorder, NullLogger<AuditController>.Instance)
        {
            ControllerContext = CreateControllerContext(actorType, actorId, tenantId, grants)
        };
    }

    public RecordingsController CreateAnonymousRecordingsController() =>
        new(Store, Uuid7Generator, AuditRecorder, NullLogger<RecordingsController>.Instance)
        {
            ControllerContext = CreateAnonymousControllerContext()
        };

    public DerivativesController CreateAnonymousDerivativesController() =>
        new(Store, Uuid7Generator,
            Options.Create(new DerivativeBlacklistOptions()),
            AuditRecorder, NullLogger<DerivativesController>.Instance)
        {
            ControllerContext = CreateAnonymousControllerContext()
        };

    public AuditController CreateAnonymousAuditController() =>
        new(Store, Uuid7Generator, AuditRecorder, NullLogger<AuditController>.Instance)
        {
            ControllerContext = CreateAnonymousControllerContext()
        };

    public static void AssertForbidden(IActionResult result)
    {
        var response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, response.StatusCode);
        Assert.IsType<ProblemDetails>(response.Value);
    }

    public static void AssertProblem(IActionResult result, int expectedStatus)
    {
        var response = Assert.IsType<ObjectResult>(result);
        Assert.Equal(expectedStatus, response.StatusCode);
        var problem = Assert.IsType<ProblemDetails>(response.Value);
        Assert.Equal(expectedStatus, problem.Status);
    }

    private static ControllerContext CreateControllerContext(
        string? actorType, string? actorId, string? tenantId, IEnumerable<string> grants)
    {
        var context = new DefaultHttpContext();
        if (actorType is not null && actorId is not null && tenantId is not null)
        {
            var claims = new List<Claim>
            {
                new("actor_id", actorId),
                new("tenant_id", tenantId),
                new("actor_type", actorType)
            };
            claims.AddRange(grants.Select(grant => new Claim("grants", grant)));
            context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "Seeded"));
        }

        return new ControllerContext { HttpContext = context };
    }

    private static ControllerContext CreateAnonymousControllerContext() =>
        new() { HttpContext = new DefaultHttpContext() };
}
