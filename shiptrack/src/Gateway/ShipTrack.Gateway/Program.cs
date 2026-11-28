using System.Threading.RateLimiting;
using ShipTrack.Gateway;
using ShipTrack.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

// Health probes must not retry: a down service should show as down quickly.
#pragma warning disable EXTEXP0001 // RemoveAllResilienceHandlers is marked experimental
builder.Services.AddHttpClient("health").RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001
builder.Services.AddSingleton(TimeProvider.System);

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()
    .WithExposedHeaders("ETag", "Location")));

// Edge rate limiting: token bucket per client IP across all proxied routes.
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("per-ip", ctx => RateLimitPartition.GetTokenBucketLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = builder.Configuration.GetValue("RateLimit:TokenLimit", 200),
            TokensPerPeriod = builder.Configuration.GetValue("RateLimit:TokensPerPeriod", 100),
            ReplenishmentPeriod = TimeSpan.FromSeconds(10),
            QueueLimit = 0,
        }));
});

var app = builder.Build();

app.UseCors();
app.UseRateLimiter();
app.UseWebSockets();

app.MapDefaultEndpoints();
app.MapSystemStatus();
app.MapGet("/", () => Results.Redirect("/api/status")).ExcludeFromDescription();
app.MapReverseProxy();

await app.RunAsync();
