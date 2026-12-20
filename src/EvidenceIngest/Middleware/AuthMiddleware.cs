using EvidenceIngest.Authentication;
using EvidenceIngest.Extensions;
namespace EvidenceIngest.Middleware;

public sealed class AuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ISeededAuthenticationServer _authenticationServer;
    private readonly ILogger<AuthMiddleware> _logger;

    public AuthMiddleware(RequestDelegate next, ISeededAuthenticationServer authenticationServer, ILogger<AuthMiddleware> logger)
    {
        _next = next;
        _authenticationServer = authenticationServer;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (IsPublicPath(context.Request.Path))
        {
            await _next(context);
            return;
        }

        var authHeader = context.Request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(authHeader) || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Authentication denied because the bearer header is missing or invalid");
            await context.WriteUnauthorizedProblemAsync("Missing or invalid Bearer token.");
            return;
        }

        var token = authHeader["Bearer ".Length..].Trim();
        if (!_authenticationServer.TryAuthenticate(token, out var principal) || principal is null)
        {
            _logger.LogWarning("Authentication denied because the bearer token is unknown");
            await context.WriteUnauthorizedProblemAsync("Unknown or invalid bearer token.");
            return;
        }

        context.User = principal;
        var caller = principal.GetCallerIdentity();
        if (caller is null)
        {
            _logger.LogWarning("Authentication denied because the seeded identity claims are incomplete");
            await context.WriteUnauthorizedProblemAsync("Invalid seeded identity.");
            return;
        }
        context.Items["Caller"] = caller;
        _logger.LogInformation("Authentication allowed for actor {ActorId} in tenant {TenantId}", caller.ActorId, caller.TenantId);

        await _next(context);
    }

    private static bool IsPublicPath(PathString path)
    {
        return path.StartsWithSegments("/health") ||
               path.StartsWithSegments("/swagger");
    }
}
