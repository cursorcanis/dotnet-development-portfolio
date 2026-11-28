using System.Diagnostics;
using System.Text.Json;

namespace ShipTrack.Gateway;

public sealed record ServiceStatus(string Name, string Status, double DurationMs, JsonElement? Details);

public sealed record SystemStatusReport(string Status, DateTimeOffset CheckedAt, IReadOnlyList<ServiceStatus> Services);

/// <summary>Fans out to every service's /health/ready and returns one report for the status page.</summary>
public static class SystemStatus
{
    public static IEndpointRouteBuilder MapSystemStatus(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/status", async (IConfiguration config, IHttpClientFactory factory, TimeProvider clock, CancellationToken ct) =>
        {
            var targets = config.GetSection("HealthTargets").Get<Dictionary<string, string>>() ?? [];
            var client = factory.CreateClient("health");

            var results = await Task.WhenAll(targets.Select(t => ProbeAsync(client, t.Key, t.Value, ct)));
            var overall = results.All(r => r.Status == "Healthy") ? "Healthy"
                : results.Any(r => r.Status == "Healthy") ? "Degraded" : "Unhealthy";

            return TypedResults.Ok(new SystemStatusReport(overall, clock.GetUtcNow(), [.. results.OrderBy(r => r.Name)]));
        }).AllowAnonymous().WithTags("Status");

        return app;
    }

    private static async Task<ServiceStatus> ProbeAsync(HttpClient client, string name, string baseUrl, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var response = await client.GetAsync(new Uri(new Uri(baseUrl), "/health/ready"), timeout.Token);
            var body = await response.Content.ReadAsStringAsync(timeout.Token);
            JsonElement? details = null;
            string status = response.IsSuccessStatusCode ? "Healthy" : "Unhealthy";
            try
            {
                using var doc = JsonDocument.Parse(body);
                details = doc.RootElement.Clone();
                if (doc.RootElement.TryGetProperty("status", out var s))
                {
                    status = s.GetString() ?? status;
                }
            }
            catch (JsonException)
            {
                // Non-JSON body: keep the HTTP-derived status.
            }
            return new ServiceStatus(name, status, sw.Elapsed.TotalMilliseconds, details);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return new ServiceStatus(name, "Unreachable", sw.Elapsed.TotalMilliseconds, null);
        }
    }
}
