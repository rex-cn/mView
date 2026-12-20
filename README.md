# EvidenceIngest — Live Engineering Exercise

This repository contains an initial pull request for a minimal multitenant **Evidence Registration** service (`EvidenceIngest`). The existing happy-path unit tests pass, and your job is to review, harden, and extend it during the interview.

> **AI Coding Tools:** You are encouraged to use your preferred AI coding assistant (Cursor, Claude Code, GitHub Copilot, etc.). Please share your screen and talk through your reasoning, prompts, and verification steps as you go.

---

## Local Setup

Requires the .NET 8 SDK (or newer — configured with `RollForward=Major` for .NET 9 / .NET 10). No Docker, database, or external network access is required.

```bash
dotnet test
```

Optionally run the HTTP API locally:

```bash
dotnet run --project src/EvidenceIngest --environment Development
```

Development requests may use a seeded bearer token from `appsettings.Development.json`:

```text
Authorization: Bearer seed-worker-alpha
Authorization: Bearer seed-user-alpha
```

Development authentication uses seeded bearer token keys, and development-only derivative blacklist
entries, from `appsettings.Development.json`.
Blacklist entries are tenant-scoped and are matched by tenant ID, actor ID, and recording ID.
The base `appsettings.json` deliberately contains no authentication tokens, and Swagger is enabled only
when running in the Development environment.

Tenant IDs are derived only from the seeded identity and are not accepted in request paths or `X-Tenant-Id` headers.

The API routes are:

```text
POST /recordings
GET  /recordings/{recordingId}
POST /recordings/{recordingId}/derivatives
GET  /audit
GET  /health
```

Derivative registration uses `(TenantId, RecordingId, DerivativeId)` as the idempotency identity.
A retry with the same derivative ID and SHA-256 hash is duplicated; a retry with a different
SHA-256 hash conflicts. Storage URI and source device changes do not affect duplicate detection.
Duplicated retries return 201 with `WasDuplicated: true`; their audit outcome is `Deny` with
detail `duplicate`, because another entity was not created. Original recordings follow the same rule.
`DerivativeId` is caller-provided and identifies the logical derivative.
`Id` is a separate server-generated UUIDv7 primary identifier and is not supplied by the caller.

---

## Service Contract & Intended Invariants

### Simulated Local Bearer Token Format

For local testing, `AuthMiddleware` accepts only configured seeded token keys from
`appsettings.Development.json`. The legacy `actorType:actorId:tenantId:grants` bearer format is
not supported and must not be sent to the service.

The configured tokens map to:

- `actor_id`: unique identifier for the user or service worker
- `actor_type`: `user` or `worker`
- `tenant_id`: authoritative tenant identifier
- `grants`: capabilities such as `evidence.read`, `evidence.register`, and `audit.read`

### Intended System Invariants

1. **Strict Tenant Isolation:** A caller authenticated to one tenant must never read, write, overwrite, or infer data belonging to another tenant — regardless of route parameters or untrusted request headers.
2. **Least-Privilege Authorisation:** Callers may only perform actions matching their granted capabilities.
3. **Idempotent Registration & Immutable Originals:**
   - Retrying the exact same registration `(tenantId, recordingId, sha256Hash)` must be idempotent and preserve the original registration record without error or duplication.
   - Attempting to re-register an existing `(tenantId, recordingId)` with a **different** `sha256Hash` must be rejected as a conflict (`409 Conflict`) — original evidence hashes are immutable.
   - Concurrent deliveries must be handled safely without corrupting state.
4. **Attributable Allow & Deny Audit Trail (Zero Credential Leakage):**
   - Both **allowed** and **denied/rejected business operations** must produce attributable audit records (tenant, actor, action, resource, outcome).
   - Authentication and request model-validation failures happen before a valid business action is executed.
     They are operationally logged and are not audited.
   - Bearer tokens, raw headers, and credentials must **never** appear in logs or audit records.
   - Authentication failures are not recording or derivative operations and are not audited.

Operational logging is separate from audit records:

- Audit entries remain tenant, actor, action, resource, and outcome records persisted for business operations.
- ILogger output is used for operational diagnostics such as authentication decisions, registration outcomes,
  database reads/writes, and unhandled exceptions.
- Logs must not include bearer tokens, raw authorization headers, credentials, or secret request values.

---

## Phase 1 Task (Start Here)

Review this PR as a senior backend engineer:

1. Identify any **security, multitenancy, authorisation, data-integrity, concurrency, or audit/logging bugs** in `src/EvidenceIngest/`.
2. Fix the issues cleanly.
3. Add automated tests in `tests/EvidenceIngest.Tests/` proving your fixes (including negative/failure cases).
4. Add a RegisterDerivative capability (POST /recordings/{recordingId}/derivatives) that links a processed derivative (e.g. a transcript or playable clip) to an original recording:
   - Request fields: derivativeId (caller-provided logical derivative ID), kind ("transcript" or "playable-clip"), sha256Hash, storageUri, sourceDeviceId.
   - Server fields: Id (server-generated UUIDv7 primary identifier), tenantId (from the authenticated identity), registeredAtUtc, registeredBy.
   - Worker-only write permission: Only worker identities (actorType == "worker") holding evidence.register for that tenant may register a derivative. Regular user callers (even if they hold evidence.register or evidence.read) must be denied (403) and audited as Deny.
   - Explicit Resource-Level Deny Override: Add support in your store/authorisation model for explicit resource-level deny rules (e.g. denying a specific actorId on a specific recordingId within a tenant). An explicit deny must override any grant.
   - Parent & Cross-Tenant Integrity: Reject if the parent recordingId does not exist in that tenant (404, never link across tenants). Enforce idempotency / - hash-conflict rules on (tenantId, recordingId, derivativeId) just like originals.
   - Audit: Record attributable Allow and Deny audit entries without leaking tokens or credentials.
   - Tests: Add automated tests proving all of the above (worker vs user, explicit deny override, cross-tenant parent rejection, idempotency/conflict, and audit entries).
