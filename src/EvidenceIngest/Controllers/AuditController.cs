using EvidenceIngest.Auditing;
using EvidenceIngest.Database;
using EvidenceIngest.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceIngest.Controllers;

[ApiController]
[Route("audit")]
public sealed class AuditController : ControllerBase
{
    private readonly IEvidenceStore _store;
    private readonly IUuid7Generator _uuid7Generator;
    private readonly IAuditRecorder _auditRecorder;
    private readonly ILogger<AuditController> _logger;

    public AuditController(IEvidenceStore store, IUuid7Generator uuid7Generator, IAuditRecorder auditRecorder, ILogger<AuditController> logger)
    {
        _store = store;
        _uuid7Generator = uuid7Generator;
        _auditRecorder = auditRecorder;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken = default)
    {
        var caller = HttpContext.User.GetCallerIdentity();
        if (caller is null)
        {
            _logger.LogWarning("Audit read denied because caller identity is missing");
            return this.UnauthorizedProblem("Caller authentication failed.");
        }
        if (!caller.Grants.Contains("audit.read"))
        {
            _logger.LogWarning("Audit read denied for actor {ActorId} in tenant {TenantId}: missing grant",
                caller.ActorId, caller.TenantId);
            await _auditRecorder.RecordAsync(caller, HttpContext.Request.Method, "audit.read",
                "audit", "Deny", "missing-grant", cancellationToken);
            return this.ForbiddenProblem("The caller lacks the required audit grant.");
        }

        var auditEntry = new AuditEntry(_uuid7Generator.NewGuid(), DateTimeOffset.UtcNow,
            caller.TenantId, caller.ActorId, caller.ActorType, "GET",
            "audit.read", "audit", "Allow", null);
        var entries = await _store.RecordAuditAndGetForTenantAsync(
            auditEntry, caller.TenantId, cancellationToken);
        _logger.LogInformation("Audit read allowed for actor {ActorId} in tenant {TenantId}, entries={EntryCount}",
            caller.ActorId, caller.TenantId, entries.Count);
        return Ok(entries.Select(entry => new AuditResponse(
            entry.Id, entry.TimestampUtc, entry.TenantId, entry.ActorId, entry.ActorType,
            entry.Method, entry.Action, entry.ResourceId, entry.Outcome, entry.Detail)));
    }

}
