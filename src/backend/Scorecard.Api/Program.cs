using System.Globalization;
using Mediator;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scorecard.Api;
using Scorecard.Api.Auth;
using Scorecard.Application.Scorecard;
using Scorecard.Infrastructure;

if (args.Contains("--healthcheck", StringComparer.Ordinal))
{
    return await HealthProbe.RunAsync();
}

var culture = CultureInfo.GetCultureInfo("tr-TR");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMediator(options =>
{
    options.ServiceLifetime = ServiceLifetime.Scoped;
    options.Assemblies = [typeof(GetScorecardQuery)];
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DependencyUnavailableHandler>();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    // Only nginx on the compose network is trusted (plan 0002, M-5); it appends the real client last.
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    options.ForwardLimit = 1;
    options.KnownProxies.Clear();
    options.KnownIPNetworks.Clear();
    var trusted = builder.Configuration["Network:TrustedProxyNetwork"];
    if (!string.IsNullOrWhiteSpace(trusted))
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(trusted));
    }
});
builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

await app.Services.InitializeDatabaseAsync(app.Configuration, app.Lifetime.ApplicationStopping);

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    // API responses (docs/security.md, Input & output); the HTML document's headers come from nginx.
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers.CacheControl = "no-store";
    await next(context);
});

// Open endpoint by design: reports Healthy / Unhealthy only (docs/security.md, AuthN / AuthZ).
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
    },
});

app.MapAuthEndpoints();

// Spec 0001: open until spec 0002 adds sign-in (specs/backlog.md B-5).
app.MapGet("/api/scorecard", async (IMediator mediator, CancellationToken cancellationToken) =>
    Results.Ok(await mediator.Send(new GetScorecardQuery(), cancellationToken)));

await app.RunAsync();
return 0;
