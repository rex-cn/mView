using EvidenceIngest.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EvidenceIngest.Tests.Middleware;

public sealed class GlobalExceptionMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_NoException_ReturnsNextResponse()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var middleware = new GlobalExceptionMiddleware(
            nextContext =>
            {
                nextContext.Response.StatusCode = StatusCodes.Status204NoContent;
                return Task.CompletedTask;
            },
            NullLogger<GlobalExceptionMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status204NoContent, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_Exception_ReturnsProblemDetails()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.TraceIdentifier = "trace-1";
        var middleware = new GlobalExceptionMiddleware(_ => throw new InvalidOperationException("secret"), NullLogger<GlobalExceptionMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.Contains("trace-1", body);
        Assert.DoesNotContain("secret", body);
        Assert.Equal("application/problem+json", context.Response.ContentType);
    }

    [Fact]
    public async Task InvokeAsync_RequestCancellation_PropagatesCancellation()
    {
        using var source = new CancellationTokenSource();
        var context = new DefaultHttpContext();
        context.RequestAborted = source.Token;
        var middleware = new GlobalExceptionMiddleware(
            _ => throw new OperationCanceledException(source.Token),
            NullLogger<GlobalExceptionMiddleware>.Instance);
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(
            () => middleware.InvokeAsync(context));
    }

    [Fact]
    public async Task InvokeAsync_ResponseStarted_RethrowsWithoutReplacingResponse()
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        var middleware = new GlobalExceptionMiddleware(
            _ => throw new InvalidOperationException("failure"),
            NullLogger<GlobalExceptionMiddleware>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => middleware.InvokeAsync(context));
    }

    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        public int StatusCode { get; set; } = 200;
        public string? ReasonPhrase { get; set; }
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public Stream Body { get; set; } = new MemoryStream();
        public bool HasStarted => true;

        public void OnStarting(Func<object, Task> callback, object state)
        {
        }

        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }
    }
}
