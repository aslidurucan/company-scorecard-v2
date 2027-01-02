using System.Globalization;
using Mediator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using Scorecard.Api;
using Scorecard.Api.Access;
using Scorecard.Api.Auth;
using Scorecard.Api.Customers;
using Scorecard.Api.Invitations;
using Scorecard.Api.Jobs;
using Scorecard.Api.Operations;
using Scorecard.Api.PasswordResets;
using Scorecard.Api.Quotes;
using Scorecard.Api.Users;
using Scorecard.Application.Common;
using Scorecard.Application.Scorecard;
using Scorecard.Infrastructure;
using Scorecard.Infrastructure.Identity;

if (args.Contains("--healthcheck", StringComparer.Ordinal))
{
    return await HealthProbe.RunAsync();
}

var culture = CultureInfo.GetCultureInfo("tr-TR");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

if (OperatorCommand.IsCommand(args))
{
    return await OperatorCommand.RunAsync(
        args, OperatorCommand.Configuration(), TimeProvider.System, Console.Out, Console.Error, CancellationToken.None);
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMediator(options =>
{
    options.ServiceLifetime = ServiceLifetime.Scoped;
    options.Assemblies = [typeof(GetScorecardQuery)];
    options.PipelineBehaviors = [typeof(AuthorizationBehavior<,>)]; // every request: role check first (spec 0003, ADR-0004)
});
builder.Services.AddProblemDetails();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false); // an unreadable body is a plain 400 everywhere
builder.Services.AddExceptionHandler<DependencyUnavailableHandler>();
builder.Services.AddExceptionHandler<AccessProblemHandler>(); // 403 / 404 and their access events (spec 0003)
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

// Sign-in and session (spec 0002, ADR-0003).
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentPrincipal, HttpCurrentPrincipal>();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<AuthOptions>((options, auth) =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = AuthOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = AuthOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = auth.CreateKey(),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero, // the default 5 minutes would make 15 minutes 20 (Known traps)
            NameClaimType = "sub",
            RoleClaimType = "role",
        };
        options.Events = new JwtBearerEvents { OnTokenValidated = SessionValidation.OnTokenValidatedAsync };
    })
    // Lifetime is checked against the app's TimeProvider, not the machine clock (plan 0002, M-1; A-2:
    // IdentityModel 8.19.2 has no public TokenValidationParameters.TimeProvider). No tolerance: nbf <= now <= exp.
    .PostConfigure<TimeProvider>((options, clock) =>
    {
        options.TimeProvider = clock;
        options.TokenValidationParameters.LifetimeValidator = (notBefore, expires, _, _) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            return expires is { } end && now <= end && (notBefore is not { } start || start <= now);
        };
    });

// Default deny (spec 0002, Req 8; closes B-5): every endpoint needs a session unless it says otherwise.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

var app = builder.Build();

await app.Services.InitializeDatabaseAsync(app.Configuration, app.Lifetime.ApplicationStopping);

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    // API responses (docs/security.md, Input & output); the HTML document's headers come from nginx.
    // Written as the response starts, so the exception handler's Response.Clear() cannot drop them from
    // 403 / 404 / 503 (plan 0003, L-5); registered first, this callback runs last and its no-store wins.
    context.Response.OnStarting(() =>
    {
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers.CacheControl = "no-store";
        return Task.CompletedTask;
    });
    await next(context);
});
app.UseAuthentication();
app.UseAuthorization();

// Open endpoint by design: reports Healthy / Unhealthy only (docs/security.md, AuthN / AuthZ).
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status503ServiceUnavailable,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
    },
}).AllowAnonymous();

app.MapAuthEndpoints();

// Needs a session (fallback policy); the organization comes from it.
app.MapGet("/api/scorecard", async (IMediator mediator, CancellationToken cancellationToken) =>
    Results.Ok(await mediator.Send(new GetScorecardQuery(), cancellationToken)));
app.MapUserEndpoints();
app.MapInvitationEndpoints();
app.MapPasswordResetEndpoints();
app.MapQuoteEndpoints();
app.MapJobEndpoints();
app.MapCustomerEndpoints();

await app.RunAsync();
return 0;
