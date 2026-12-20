using Microsoft.Extensions.Options;

namespace EvidenceIngest.Authentication;

public sealed class SeededAuthenticationOptionsValidator : IValidateOptions<SeededAuthenticationOptions>
{
    public ValidateOptionsResult Validate(string? name, SeededAuthenticationOptions options)
    {
        var failures = new List<string>();
        var tokenValues = new HashSet<string>(StringComparer.Ordinal);

        if (options.Tokens.Count == 0)
        {
            failures.Add("Authentication:Tokens must contain at least one token.");
            return ValidateOptionsResult.Fail(failures);
        }

        for (var index = 0; index < options.Tokens.Count; index++)
        {
            var token = options.Tokens[index];
            var prefix = $"Authentication:Tokens[{index}]";

            if (token is null)
            {
                failures.Add($"{prefix} is required.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(token.Value))
            {
                failures.Add($"{prefix}.Value is required.");
            }
            else if (!tokenValues.Add(token.Value))
            {
                failures.Add($"{prefix}.Value must be unique.");
            }

            if (string.IsNullOrWhiteSpace(token.ActorId))
            {
                failures.Add($"{prefix}.ActorId is required.");
            }

            if (string.IsNullOrWhiteSpace(token.TenantId))
            {
                failures.Add($"{prefix}.TenantId is required.");
            }

            if (token.ActorType is not ("user" or "worker"))
            {
                failures.Add($"{prefix}.ActorType must be 'user' or 'worker'.");
            }

            if (token.Grants is null || token.Grants.All(string.IsNullOrWhiteSpace))
            {
                failures.Add($"{prefix}.Grants must contain at least one grant.");
            }
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
