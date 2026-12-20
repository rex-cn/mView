using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace EvidenceIngest.Extensions;

public static class ProblemDetailsExtensions
{
    private static readonly JsonSerializerOptions WebJsonOptions =
        new(JsonSerializerDefaults.Web);

    public static ObjectResult Problem(
        this ControllerBase controller, int status, string title, string detail)
    {
        return controller.StatusCode(status, CreateProblemDetails(
            status, title, detail, controller.Request.Path));
    }

    public static ObjectResult BadRequestProblem(this ControllerBase controller, string detail) =>
        controller.Problem(StatusCodes.Status400BadRequest, "Invalid request", detail);

    public static ObjectResult UnauthorizedProblem(this ControllerBase controller, string detail) =>
        controller.Problem(StatusCodes.Status401Unauthorized, "Unauthorized", detail);

    public static ObjectResult ForbiddenProblem(this ControllerBase controller, string detail) =>
        controller.Problem(StatusCodes.Status403Forbidden, "Forbidden", detail);

    public static ObjectResult NotFoundProblem(this ControllerBase controller, string detail) =>
        controller.Problem(StatusCodes.Status404NotFound, "Resource not found", detail);

    public static ObjectResult ConflictProblem(
        this ControllerBase controller, string title, string detail) =>
        controller.Problem(StatusCodes.Status409Conflict, title, detail);

    public static Task WriteUnauthorizedProblemAsync(this HttpContext context, string detail)
    {
        var problem = CreateProblemDetails(
            StatusCodes.Status401Unauthorized, "Unauthorized", detail, context.Request.Path);
        return context.WriteProblemAsync(problem);
    }

    public static Task WriteProblemAsync(this HttpContext context, ProblemDetails problem)
    {
        context.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";
        return context.Response.WriteAsync(JsonSerializer.Serialize(problem, WebJsonOptions));
    }

    private static ProblemDetails CreateProblemDetails(
        int status, string title, string detail, string instance) =>
        new()
        {
            Status = status,
            Title = title,
            Detail = detail,
            Instance = instance
        };
}
