using System.Security.Claims;
using EvidenceIngest.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace EvidenceIngest.Tests.Middleware;

public sealed class ModelStateResponseFactoryTests
{
    [Fact]
    public void Create_InvalidRequest_LogsIdentityAndFieldsWithoutValues()
    {
        var provider = new RecordingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.AddProvider(provider));
        using var services = new ServiceCollection()
            .AddSingleton<ILoggerFactory>(loggerFactory)
            .BuildServiceProvider();
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("tenant_id", "tenant-alpha"),
                new Claim("actor_id", "actor-1"),
                new Claim("actor_type", "worker")
            ]))
        };
        httpContext.Request.Method = "POST";
        httpContext.Request.Path = "/recordings";
        var modelState = new ModelStateDictionary();
        modelState.AddModelError("Sha256Hash", "secret input");
        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ActionDescriptor(),
            modelState);

        var response = ModelStateResponseFactory.Create(actionContext);

        var badRequest = Assert.IsType<BadRequestObjectResult>(response);
        Assert.IsType<ValidationProblemDetails>(badRequest.Value);
        var message = Assert.Single(provider.Messages);
        Assert.Contains("tenant-alpha", message);
        Assert.Contains("actor-1", message);
        Assert.Contains("Sha256Hash", message);
        Assert.DoesNotContain("secret input", message);
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider
    {
        public List<string> Messages { get; } = [];

        public ILogger CreateLogger(string categoryName) => new RecordingLogger(Messages);

        public void Dispose()
        {
        }
    }

    private sealed class RecordingLogger(List<string> messages) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            messages.Add(formatter(state, exception));
        }
    }
}
