using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using WealthPortal.Api.Configuration;
using WealthPortal.Api.Middleware;
using WealthPortal.Application;
using WealthPortal.Application.Abstractions;
using WealthPortal.Infrastructure;
using WealthPortal.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

// ---------- Services (the dependency injection container) ----------

if (!builder.Environment.IsDevelopment())
{
    // One JSON object per line, which CloudWatch can search by field.
    builder.Logging.ClearProviders();
    builder.Logging.AddJsonConsole(o => o.IncludeScopes = true);
}

builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = 6 * 1024 * 1024; // 5 MB document plus multipart overhead
});

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();

builder.Services.AddControllers().AddJsonOptions(o =>
{
    o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    // Numbers are not accepted for enums: 99 is not a status.
    o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
    o.JsonSerializerOptions.RespectRequiredConstructorParameters = true;
    o.JsonSerializerOptions.RespectNullableAnnotations = true;
});

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddPortalAuthentication();
builder.Services.AddPortalRateLimiting(builder.Configuration);
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database", tags: ["ready"]);

if (builder.Configuration.GetValue("Proxy:TrustForwardedHeaders", false))
{
    // Behind a load balancer the real client IP and scheme arrive in headers.
    // Only enable when nothing but the load balancer can reach the app.
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear();
        o.KnownProxies.Clear();
        o.ForwardLimit = 1;
    });
}

var app = builder.Build();

// ---------- Middleware pipeline (order matters: each one wraps the next) ----------

if (app.Configuration.GetValue("Proxy:TrustForwardedHeaders", false)) app.UseForwardedHeaders();
app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseMiddleware<SecurityHeadersMiddleware>();

app.UseDefaultFiles();
app.UseStaticFiles(); // the built React app, when present in wwwroot
// Before authorization, whose fallback policy would otherwise ask for a sign-in.
if (app.Environment.IsDevelopment())
    app.UseSwaggerUI(o => o.SwaggerEndpoint("/openapi/v1.json", "Wealth Portal API"));
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();  // after authentication, so limits can be per user
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains("ready") }).AllowAnonymous();

if (app.Environment.IsDevelopment())
    app.MapOpenApi().AllowAnonymous();

// Unknown API paths must be a JSON 404, not the React page.
app.Map("/api/{**rest}", () => Results.Problem(statusCode: StatusCodes.Status404NotFound)).AllowAnonymous();
app.MapFallbackToFile("index.html").AllowAnonymous();

// ---------- Startup work ----------

if (app.Configuration.GetValue("Database:MigrateOnStartup", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedAsync();
}

app.Run();

/// <summary>Makes the generated Program class visible to the integration tests.</summary>
public partial class Program;
