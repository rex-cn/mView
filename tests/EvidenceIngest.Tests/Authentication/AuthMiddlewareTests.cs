using EvidenceIngest.Authentication;
using EvidenceIngest.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvidenceIngest.Tests.Authentication;

public sealed class AuthMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_MissingBearerHeader_ReturnsUnauthorized()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var server = CreateServer();
        var middleware = new AuthMiddleware(_ => Task.CompletedTask, server, NullLogger<AuthMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_NonBearerScheme_ReturnsUnauthorized()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Basic seed-worker-alpha";
        context.Response.Body = new MemoryStream();
        var server = CreateServer();
        var middleware = new AuthMiddleware(_ => Task.CompletedTask, server, NullLogger<AuthMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_UnknownSeededToken_ReturnsUnauthorized()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer unknown-token";
        context.Response.Body = new MemoryStream();
        var server = CreateServer();
        var middleware = new AuthMiddleware(_ => Task.CompletedTask, server, NullLogger<AuthMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/swagger")]
    [InlineData("/swagger/v1/swagger.json")]
    public async Task InvokeAsync_PublicPath_BypassesAuthentication(string path)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        var server = CreateServer();
        var nextCalled = false;
        var middleware = new AuthMiddleware(nextContext =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, server, NullLogger<AuthMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.False(context.Items.ContainsKey("Caller"));
    }

    [Fact]
    public async Task InvokeAsync_ConfiguredToken_SetsCallerContext()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer seed-worker-alpha";
        context.Response.Body = new MemoryStream();
        var server = CreateServer();
        var nextCalled = false;
        var middleware = new AuthMiddleware(nextContext =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        }, server, NullLogger<AuthMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.True(nextCalled);
        Assert.True(context.Items.ContainsKey("Caller"));
    }

    [Fact]
    public async Task InvokeAsync_ConfiguredTokenMissingIdentityClaims_ReturnsUnauthorized()
    {
        var options = Options.Create(new SeededAuthenticationOptions
        {
            Tokens =
            [
                new SeededToken
                {
                    Value = "seed-invalid",
                    ActorId = "",
                    ActorType = "worker",
                    TenantId = "",
                    Grants = []
                }
            ]
        });
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer seed-invalid";
        context.Response.Body = new MemoryStream();
        var middleware = new AuthMiddleware(_ => Task.CompletedTask,
            new SeededAuthenticationServer(options, NullLogger<SeededAuthenticationServer>.Instance),
            NullLogger<AuthMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
    }

    private static SeededAuthenticationServer CreateServer()
    {
        var options = Options.Create(new SeededAuthenticationOptions
        {
            Tokens =
            [
                new SeededToken
                {
                    Value = "seed-worker-alpha",
                    ActorId = "ingest-1",
                    ActorType = "worker",
                    TenantId = "tenant-alpha",
                    Grants = ["evidence.register", "evidence.read"]
                }
            ]
        });
        return new SeededAuthenticationServer(options, NullLogger<SeededAuthenticationServer>.Instance);
    }
}
