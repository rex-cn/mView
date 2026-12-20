using EvidenceIngest.Authentication;
using EvidenceIngest.Auditing;
using EvidenceIngest.Database;
using EvidenceIngest.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace EvidenceIngest.Controllers;

[ApiController]
[Route("recordings/{recordingId}/derivatives")]
public sealed class DerivativesController : ControllerBase
{
    private readonly IEvidenceStore _store;
    private readonly IUuid7Generator _uuid7Generator;
    private readonly IOptions<DerivativeBlacklistOptions> _blacklist;
    private readonly IAuditRecorder _auditRecorder;
    private readonly ILogger<DerivativesController> _logger;

    public DerivativesController(IEvidenceStore store, IUuid7Generator uuid7Generator,
        IOptions<DerivativeBlacklistOptions> blacklist, IAuditRecorder auditRecorder, ILogger<DerivativesController> logger)
    {
        _store = store;
        _uuid7Generator = uuid7Generator;
        _blacklist = blacklist;
        _auditRecorder = auditRecorder;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> Register(string recordingId, [FromBody] RegisterDerivativeRequest request, CancellationToken cancellationToken = default)
    {
        var caller = HttpContext.User.GetCallerIdentity();
        if (caller is null)
        {
            _logger.LogWarning("Derivative register denied because caller identity is missing");
            return this.UnauthorizedProblem("Caller authentication failed.");
        }
        if (caller.ActorType != "worker")
        {
            _logger.LogWarning("Derivative register denied for actor {ActorId}: worker identity required", caller.ActorId);
            await _auditRecorder.RecordAsync(caller, HttpContext.Request.Method,
                "evidence.register.derivative", recordingId?.Trim() ?? "unknown", "Deny", "worker-required", cancellationToken);
            return this.ForbiddenProblem("Derivative registration requires a worker identity.");
        }
        if (!caller.Grants.Contains("evidence.register"))
        {
            _logger.LogWarning("Derivative register denied for actor {ActorId}: missing grant", caller.ActorId);
            await _auditRecorder.RecordAsync(caller, HttpContext.Request.Method,
                "evidence.register.derivative", recordingId?.Trim() ?? "unknown", "Deny", "missing-grant", cancellationToken);
            return this.ForbiddenProblem("The caller lacks the required grant.");
        }
        if (string.IsNullOrWhiteSpace(recordingId))
        {
            _logger.LogWarning("Derivative register denied for actor {ActorId}: invalid recording id", caller.ActorId);
            await _auditRecorder.RecordAsync(caller, HttpContext.Request.Method, "evidence.register.derivative", "unknown", "Deny", "invalid-request", cancellationToken);
            return this.BadRequestProblem("RecordingId is required.");
        }
        if (!request.HasDataIntegrity(out var validationError))
        {
            _logger.LogWarning("Derivative register denied for actor {ActorId}: invalid request", caller.ActorId);
            await _auditRecorder.RecordAsync(caller, HttpContext.Request.Method, "evidence.register.derivative", recordingId?.Trim() ?? "unknown", "Deny", "invalid-request", cancellationToken);
            return this.BadRequestProblem(validationError);
        }
        if (_blacklist.Value.Entries.Any(entry =>
            string.Equals(entry.TenantId, caller.TenantId, StringComparison.Ordinal) &&
            string.Equals(entry.ActorId, caller.ActorId, StringComparison.Ordinal) &&
            string.Equals(entry.RecordingId, recordingId.Trim(), StringComparison.Ordinal)))
        {
            _logger.LogWarning("Derivative register denied for actor {ActorId}, recording {RecordingId}: resource blacklist match",
                caller.ActorId, recordingId);
            await _auditRecorder.RecordAsync(caller, HttpContext.Request.Method, "evidence.register.derivative", recordingId.Trim(), "Deny", "resource-deny", cancellationToken);
            return this.ForbiddenProblem("Derivative registration is denied for this recording.");
        }

        var record = new DerivativeRecordEntry(_uuid7Generator.NewGuid(), caller.TenantId, recordingId.Trim(),
            request.DerivativeId.Trim(), request.Kind.Trim(), request.Sha256Hash.Trim(), request.StorageUri.Trim(),
            request.SourceDeviceId.Trim(), DateTimeOffset.UtcNow, caller.ActorId);

        var auditEntry = new AuditEntry(_uuid7Generator.NewGuid(), DateTimeOffset.UtcNow,
            caller.TenantId, caller.ActorId, caller.ActorType, "POST", "evidence.register.derivative", recordingId, "Pending", null);
        var result = await _store.RegisterDerivativeAsync(record, auditEntry, cancellationToken);
        if (result.ParentNotFound)
        {
            _logger.LogWarning("Derivative register denied for actor {ActorId}, recording {RecordingId}: parent not found",
                caller.ActorId, recordingId);
            return this.NotFoundProblem("Parent recording not found.");
        }
        if (result.HashConflict)
        {
            _logger.LogWarning("Derivative register conflict for actor {ActorId}, recording {RecordingId}, derivative {DerivativeId}",
                caller.ActorId, recordingId, request.DerivativeId);
            return this.ConflictProblem(
                "Immutable derivative hash conflict",
                "The supplied hash conflicts with the existing derivative.");
        }

        if (result.WasDuplicated)
        {
            _logger.LogInformation(
                "Derivative duplicate retry accepted for actor {ActorId}, recording {RecordingId}, derivative {DerivativeId}; new entity creation denied",
                caller.ActorId, recordingId, request.DerivativeId);
        }
        else
        {
            _logger.LogInformation(
                "Derivative created for actor {ActorId}, recording {RecordingId}, derivative {DerivativeId}",
                caller.ActorId, recordingId, request.DerivativeId);
        }
        return StatusCode(StatusCodes.Status201Created, new RegistrationResponse<DerivativeResponse>(ToDerivativeResponse(result.Value!), result.WasDuplicated));
    }

    private static DerivativeResponse ToDerivativeResponse(DerivativeRecordEntry record) =>
        new(record.Id, record.RecordingId, record.DerivativeId, record.Kind, record.Sha256Hash,
            record.StorageUri, record.SourceDeviceId, record.RegisteredAtUtc, record.RegisteredBy);

}
