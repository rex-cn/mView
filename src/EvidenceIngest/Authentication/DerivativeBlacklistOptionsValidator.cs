using Microsoft.Extensions.Options;

namespace EvidenceIngest.Authentication;

public sealed class DerivativeBlacklistOptionsValidator : IValidateOptions<DerivativeBlacklistOptions>
{
    public ValidateOptionsResult Validate(string? name, DerivativeBlacklistOptions options)
    {
        var failures = new List<string>();
        var entries = new HashSet<(string TenantId, string ActorId, string RecordingId)>();

        for (var index = 0; index < options.Entries.Count; index++)
        {
            var entry = options.Entries[index];
            var prefix = $"DerivativeBlacklist:Entries[{index}]";

            if (entry is null)
            {
                failures.Add($"{prefix} is required.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(entry.TenantId))
            {
                failures.Add($"{prefix}.TenantId is required.");
            }
            if (string.IsNullOrWhiteSpace(entry.ActorId))
            {
                failures.Add($"{prefix}.ActorId is required.");
            }

            if (string.IsNullOrWhiteSpace(entry.RecordingId))
            {
                failures.Add($"{prefix}.RecordingId is required.");
            }

            if (!string.IsNullOrWhiteSpace(entry.TenantId) &&
                !string.IsNullOrWhiteSpace(entry.ActorId) &&
                !string.IsNullOrWhiteSpace(entry.RecordingId) &&
                !entries.Add((entry.TenantId, entry.ActorId, entry.RecordingId)))
            {
                failures.Add($"{prefix} duplicates an earlier tenant, actor, and recording combination.");
            }

        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
