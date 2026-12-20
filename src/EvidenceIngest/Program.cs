using EvidenceIngest.Auditing;
using EvidenceIngest.Authentication;
using EvidenceIngest.Database;
using EvidenceIngest.Extensions;
using EvidenceIngest.Middleware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace EvidenceIngest;

public partial class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddDbContext<EvidenceDbContext>(options => options.UseInMemoryDatabase("EvidenceIngest"));
        builder.Services.AddScoped<IEvidenceDbContext>(serviceProvider => serviceProvider.GetRequiredService<EvidenceDbContext>());
        builder.Services.AddScoped<IEvidenceStore, EvidenceStore>();
        builder.Services.AddScoped<IAuditRecorder, AuditRecorder>();
        builder.Services.AddSingleton<IUuid7Generator, Uuid7Generator>();
        builder.Services.AddSingleton<IValidateOptions<SeededAuthenticationOptions>,
            SeededAuthenticationOptionsValidator>();
        builder.Services.AddSingleton<IValidateOptions<DerivativeBlacklistOptions>,
            DerivativeBlacklistOptionsValidator>();
        builder.Services.AddControllers()
            .ConfigureApiBehaviorOptions(options =>
                options.InvalidModelStateResponseFactory = ModelStateResponseFactory.Create);
        builder.Services
            .AddOptions<SeededAuthenticationOptions>()
            .Bind(builder.Configuration.GetSection("Authentication"))
            .ValidateOnStart();
        builder.Services
            .AddOptions<DerivativeBlacklistOptions>()
            .Bind(builder.Configuration.GetSection("DerivativeBlacklist"))
            .ValidateOnStart();
        builder.Services.AddHealthChecks();
        builder.Services.AddSwaggerGen();
        builder.Services.AddSingleton<ISeededAuthenticationServer, SeededAuthenticationServer>();

        var app = builder.Build();

        app.UseMiddleware<GlobalExceptionMiddleware>();
        app.UseStatusCodePages(async statusContext =>
        {
            if (statusContext.HttpContext.Response.HasStarted)
            {
                return;
            }
            await statusContext.HttpContext.WriteProblemAsync(new ProblemDetails
            {
                Status = statusContext.HttpContext.Response.StatusCode,
                Title = statusContext.HttpContext.Response.StatusCode == StatusCodes.Status404NotFound
                    ? "Resource not found."
                    : "The request could not be completed.",
                Instance = statusContext.HttpContext.Request.Path
            });
        });
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }
        app.UseMiddleware<AuthMiddleware>();
        app.MapControllers();
        app.MapHealthChecks("/health");

        app.Run();
    }
}
