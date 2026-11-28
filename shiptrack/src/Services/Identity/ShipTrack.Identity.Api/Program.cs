using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShipTrack.Identity.Api.Data;
using ShipTrack.Identity.Api.Endpoints;
using ShipTrack.Identity.Api.Services;
using ShipTrack.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddOpenApiDefaults();
builder.AddShipTrackJwtAuthentication();
builder.Services.AddValidation();

var connectionString = builder.Configuration.GetRequiredConnectionString("IdentityDb");
builder.Services.AddDbContext<AppIdentityDbContext>(o =>
    o.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure()));
builder.Services.AddHealthChecks().AddSqlServer(connectionString, name: "sqlserver", tags: [ServiceDefaultsExtensions.ReadyTag]);

builder.Services
    .AddIdentityCore<AppUser>(o =>
    {
        o.User.RequireUniqueEmail = true;
        o.Password.RequiredLength = 8;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppIdentityDbContext>()
    .AddSignInManager();

// GitHub OAuth is optional: it switches on only when credentials are supplied.
var auth = builder.Services.AddAuthentication();
auth.AddCookie(AuthEndpoints.ExternalCookie, o =>
{
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromMinutes(5);
});
if (!string.IsNullOrWhiteSpace(builder.Configuration["GitHub:ClientId"]))
{
    auth.AddGitHub(o =>
    {
        o.ClientId = builder.Configuration["GitHub:ClientId"]!;
        o.ClientSecret = builder.Configuration["GitHub:ClientSecret"]!;
        o.CallbackPath = "/api/auth/signin-github";
        o.SignInScheme = AuthEndpoints.ExternalCookie;
        o.Scope.Add("user:email");
        o.CorrelationCookie.SameSite = SameSiteMode.Lax;
        o.CorrelationCookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    });
}

builder.Services.Configure<FrontendOptions>(builder.Configuration.GetSection("Frontend"));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<AuthService>();

// Brute-force protection on credential endpoints: 10 attempts per minute per client IP.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.AuthRateLimit, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

// Trust X-Forwarded-* from the gateway so OAuth redirect URIs use the public host.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapOpenApiDefaults("ShipTrack Identity API");
app.MapDefaultEndpoints();
app.MapAuthEndpoints();

await IdentitySeeder.SeedAsync(app.Services, app.Configuration, app.Logger);

await app.RunAsync();

/// <summary>Exposed for WebApplicationFactory-based tests.</summary>
public partial class Program;
