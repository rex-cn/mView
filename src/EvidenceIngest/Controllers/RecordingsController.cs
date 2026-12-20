using EvidenceIngest.Auditing;
using EvidenceIngest.Database;
using EvidenceIngest.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceIngest.Controllers;

[ApiController]
[Route("recordings")]
public sealed class RecordingsController : ControllerBase
{
    private readonly IEvidenceStore _store;
    private readonly IUuid7Generator _uuid7Generator;
    private readonly IAuditRecorder _auditRecorder;
    private readonly ILogger<RecordingsController> _logger;

    public RecordingsController(IEvidenceStore store, IUuid7Generator uuid7Generator, IAuditRecorder auditRecorder, ILogger<RecordingsController> logger)
    {
        _store = store;
        _uuid7Generator = uuid7Generator;
        _auditRecorder = auditRecorder;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var caller = HttpContext.User.GetCallerIdentity();
        if (caller is null)
        {
            _logger.LogWarning("Recording register denied because caller identity is missing");
            return this.UnauthorizedProblem("Caller authentication failed.");
        }
        if (!caller.Grants.Contains("evidence.register"))
        {
            _logger.LogWarning("Recording register denied for actor {ActorId} in tenant {TenantId}: missing grant",
                caller.ActorId, caller.TenantId);
            return await DenyAsync(cancellationToken, caller.TenantId, caller.ActorId, caller.ActorType,
                request.RecordingId?.Trim() ?? "unknown", "evidence.register", "missing-grant");
        }
        if (!request.HasDataIntegrity(out var validationError))
        {
            _logger.LogWarning("Recording register denied for actor {ActorId} in tenant {TenantId}: invalid request {validationError}",
                caller.ActorId, caller.TenantId, validationError);
            return await DenyAsync(cancellationToken, caller.TenantId, caller.ActorId, caller.ActorType,
                request.RecordingId?.Trim() ?? "unknown", "evidence.register", "invalid-request");
        }
        var record = new RecordingEntry(_uuid7Generator.NewGuid(), caller.TenantId, request.RecordingId.Trim(),
            request.SourceDeviceId.Trim(), request.Sha256Hash.Trim(), request.StorageUri.Trim(),
            DateTimeOffset.UtcNow, caller.ActorId);

        var auditEntry = new AuditEntry(_uuid7Generator.NewGuid(), DateTimeOffset.UtcNow,
            caller.TenantId, caller.ActorId, caller.ActorType, "POST",
            "evidence.register", record.RecordingId, "Pending", null);
        var result = await _store.RegisterRecordingAsync(record, auditEntry, cancellationToken);
        if (result.HashConflict)
        {
            _logger.LogWarning("Recording register conflict for actor {ActorId} in tenant {TenantId}, recording {RecordingId}",
                caller.ActorId, caller.TenantId, request.RecordingId);
            return this.ConflictProblem(
                "Immutable recording hash conflict",
                "The supplied hash conflicts with the existing original.");
        }

        if (result.WasDuplicated)
        {
            _logger.LogInformation(
                "Recording duplicate retry accepted for actor {ActorId} in tenant {TenantId}, recording {RecordingId}; new entity creation denied",
                caller.ActorId, caller.TenantId, request.RecordingId);
        }
        else
        {
            _logger.LogInformation(
                "Recording created for actor {ActorId} in tenant {TenantId}, recording {RecordingId}",
                caller.ActorId, caller.TenantId, request.RecordingId);
        }
        return StatusCode(StatusCodes.Status201Created, new RegistrationResponse<RecordingResponse>(Map(result.Value!), result.WasDuplicated));
    }

    [HttpGet("{recordingId}")]
    public async Task<IActionResult> Get(string recordingId, CancellationToken cancellationToken = default)
    {
        var caller = HttpContext.User.GetCallerIdentity();
        if (caller is null)
        {
            _logger.LogWarning("Recording read denied because caller identity is missing");
            return this.UnauthorizedProblem("Caller authentication failed.");
        }
        if (!caller.Grants.Contains("evidence.read"))
        {
            _logger.LogWarning("Recording read denied for actor {ActorId} in tenant {TenantId}: missing grant",
                caller.ActorId, caller.TenantId);
            return await DenyAsync(cancellationToken, caller.TenantId, caller.ActorId, caller.ActorType,
                recordingId ?? "unknown", "evidence.read", "missing-grant");
        }
        if (string.IsNullOrWhiteSpace(recordingId))
        {
            _logger.LogWarning("Recording read denied for actor {ActorId} in tenant {TenantId}: invalid recording id",
                caller.ActorId, caller.TenantId);
            return await DenyAsync(cancellationToken, caller.TenantId, caller.ActorId, caller.ActorType,
                "unknown", "evidence.read", "invalid-request");
        }
        var record = await _store.GetRecordingAsync(caller.TenantId, recordingId.Trim(), cancellationToken);
        if (record is null)
        {
            _logger.LogWarning("Recording read denied for actor {ActorId} in tenant {TenantId}: recording {RecordingId} not found",
                caller.ActorId, caller.TenantId, recordingId);
            await _auditRecorder.RecordAsync(caller, "GET", "evidence.read", recordingId.Trim(),
                "Deny", "resource-not-found", cancellationToken);
            return this.NotFoundProblem("Recording not found.");
        }
        _logger.LogInformation("Recording read allowed for actor {ActorId} in tenant {TenantId}, recording {RecordingId}",
            caller.ActorId, caller.TenantId, recordingId);
        await _auditRecorder.RecordAsync(caller, "GET", "evidence.read", recordingId.Trim(),
            "Allow", null, cancellationToken);
        return Ok(Map(record));
    }

    private static RecordingResponse Map(RecordingEntry record) =>
        new(record.Id, record.RecordingId, record.SourceDeviceId, record.Sha256Hash, record.StorageUri, record.RegisteredAtUtc, record.RegisteredBy);

    private async Task<IActionResult> DenyAsync(CancellationToken cancellationToken, string tenantId, string actorId,
        string actorType, string resourceId, string action, string detail)
    {
        await _auditRecorder.RecordAsync(tenantId, actorId, actorType, HttpContext.Request.Method,
            action, resourceId, "Deny", detail, cancellationToken);
        return detail switch
        {
            "missing-grant" => this.ForbiddenProblem("The caller lacks the required grant."),
            _ => this.BadRequestProblem("The request failed data integrity validation."),
        };
    }

}
