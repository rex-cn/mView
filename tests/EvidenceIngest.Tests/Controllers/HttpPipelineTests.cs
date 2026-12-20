using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace EvidenceIngest.Tests.Controllers;

public sealed class HttpPipelineTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public HttpPipelineTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task MissingBearerToken_ReturnsUnauthorizedProblemDetails()
    {
        var response = await _client.GetAsync("/recordings/recording-1");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(StatusCodes.Status401Unauthorized, problem!.Status);
        Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"title\":", json);
        Assert.DoesNotContain("\"Title\":", json);
    }

    [Fact]
    public async Task MissingGrant_ReturnsForbiddenProblemDetails()
    {
        using var request = CreateRequest(
            "seed-worker-alpha-read",
            new RegisterRequest("recording-1", "device-1",
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                "s3://vault/recording-1"));

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(StatusCodes.Status403Forbidden, problem!.Status);
    }

    [Fact]
    public async Task InvalidModel_ReturnsValidationProblemDetails()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/recordings")
        {
            Content = JsonContent.Create(new { recordingId = "recording-1" })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", "seed-worker-alpha");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(StatusCodes.Status400BadRequest, problem!.Status);
        Assert.Contains("Sha256Hash", problem.Errors.Keys);
    }

    [Fact]
    public async Task UserRegisteringDerivative_ReturnsForbiddenProblemDetails()
    {
        await CreateRecordingAsync("recording-user-denied");
        using var request = new HttpRequestMessage(
            HttpMethod.Post, "/recordings/recording-user-denied/derivatives")
        {
            Content = JsonContent.Create(new RegisterDerivativeRequest(
                "derivative-1", "transcript",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                "s3://vault/transcript", "device-1"))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", "seed-user-alpha");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(StatusCodes.Status403Forbidden, problem!.Status);
    }

    [Fact]
    public async Task MissingParent_ReturnsNotFoundProblemDetails()
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post, "/recordings/missing-parent/derivatives")
        {
            Content = JsonContent.Create(new RegisterDerivativeRequest(
                "derivative-1", "transcript",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                "s3://vault/transcript", "device-1"))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", "seed-worker-alpha");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(StatusCodes.Status404NotFound, problem!.Status);
    }

    [Fact]
    public async Task HashConflict_ReturnsConflictProblemDetails()
    {
        var recordingId = $"recording-conflict-{Guid.NewGuid():N}";
        await CreateRecordingAsync(recordingId);
        using var request = CreateRequest("seed-worker-alpha",
            new RegisterRequest(recordingId, "device-2",
                "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                "s3://vault/recording-2"));

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(StatusCodes.Status409Conflict, problem!.Status);
    }

    [Fact]
    public async Task UnknownRoute_ReturnsProblemDetailsJson()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/unknown-route");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer", "seed-worker-alpha");

        var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.StartsWith("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"title\":", json);
    }

    private static HttpRequestMessage CreateRequest(string token, RegisterRequest request)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, "/recordings")
        {
            Content = JsonContent.Create(request)
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return message;
    }

    private async Task CreateRecordingAsync(string recordingId)
    {
        using var request = CreateRequest("seed-worker-alpha",
            new RegisterRequest(recordingId, "device-1",
                "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                "s3://vault/recording-1"));
        var response = await _client.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }
}
