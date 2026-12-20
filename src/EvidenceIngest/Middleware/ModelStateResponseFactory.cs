using EvidenceIngest.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceIngest.Middleware;

public static class ModelStateResponseFactory
{
    public static IActionResult Create(ActionContext context)
    {
        var logger = context.HttpContext.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(ModelStateResponseFactory));
        var caller = context.HttpContext.User.GetCallerIdentity();
        var invalidFields = context.ModelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .Select(entry => entry.Key)
            .OrderBy(field => field, StringComparer.Ordinal)
            .ToArray();

        logger.LogWarning(
            "Request model validation failed for {Method} {Path}, tenant {TenantId}, actor {ActorId}, fields {InvalidFields}",
            context.HttpContext.Request.Method,
            context.HttpContext.Request.Path,
            caller?.TenantId ?? "unknown",
            caller?.ActorId ?? "anonymous",
            invalidFields);

        return new BadRequestObjectResult(new ValidationProblemDetails(context.ModelState)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Request validation failed.",
            Instance = context.HttpContext.Request.Path
        });
    }
}
