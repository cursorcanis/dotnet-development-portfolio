using System.Text.Json;
using Azure.Monitor.OpenTelemetry.AspNetCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using Serilog;

namespace ShipTrack.ServiceDefaults;

/// <summary>
/// One call per service wires up the cross-cutting concerns every ShipTrack process needs.
/// Modeled on the .NET Aspire "ServiceDefaults" pattern, but without a hard Aspire dependency.
/// </summary>
public static class ServiceDefaultsExtensions
{
    /// <summary>Tag used for checks that must pass before the service receives traffic.</summary>
    public const string ReadyTag = "ready";

    /// <summary>Extra <see cref="System.Diagnostics.ActivitySource"/> names a service wants traced (MassTransit, MongoDB...).</summary>
    public static IHostApplicationBuilder AddServiceDefaults(
        this IHostApplicationBuilder builder,
        params string[] extraActivitySources)
    {
        builder.AddStructuredLogging();
        builder.AddOpenTelemetryDefaults(extraActivitySources);

        builder.Services.AddProblemDetails();
        builder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter()));
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), ["live"]);

        // Every typed/named HttpClient gets retries, timeouts and a circuit breaker by default.
        builder.Services.ConfigureHttpClientDefaults(http => http.AddStandardResilienceHandler());

        return builder;
    }

    private static void AddStructuredLogging(this IHostApplicationBuilder builder)
    {
        builder.Services.AddSerilog(
            (services, lc) => lc
                .ReadFrom.Configuration(builder.Configuration)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("service", builder.Environment.ApplicationName)
                .WriteTo.Console(
                    outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}",
                    formatProvider: System.Globalization.CultureInfo.InvariantCulture),
            preserveStaticLogger: false,
            // Keep other providers (OpenTelemetry) receiving log events too.
            writeToProviders: true);
    }

    private static void AddOpenTelemetryDefaults(this IHostApplicationBuilder builder, string[] extraActivitySources)
    {
        var serviceName = builder.Configuration["OTEL_SERVICE_NAME"] ?? builder.Environment.ApplicationName;

        builder.Logging.AddOpenTelemetry(o =>
        {
            o.IncludeFormattedMessage = true;
            o.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .ConfigureResource(r => r.AddService(serviceName))
            .WithMetrics(m => m
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter("ShipTrack.*"))
            .WithTracing(t =>
            {
                t.AddSource(serviceName)
                    .AddAspNetCoreInstrumentation(o =>
                        // Health probes are noise in a trace view.
                        o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                    .AddHttpClientInstrumentation();
                foreach (var source in extraActivitySources)
                {
                    t.AddSource(source);
                }
            });

        // Same instrumentation, different backend per environment:
        //   local  → OTLP to the Aspire dashboard container (docker-compose sets OTEL_EXPORTER_OTLP_ENDPOINT)
        //   Azure  → Application Insights (Bicep sets APPLICATIONINSIGHTS_CONNECTION_STRING)
        if (!string.IsNullOrWhiteSpace(builder.Configuration["APPLICATIONINSIGHTS_CONNECTION_STRING"]))
        {
            builder.Services.AddOpenTelemetry().UseAzureMonitor();
        }
        else if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }
    }

    /// <summary>Maps <c>/health/live</c> (process up) and <c>/health/ready</c> (dependencies reachable).</summary>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains("live"),
            ResponseWriter = WriteHealthJson,
        }).AllowAnonymous();

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = r => r.Tags.Contains("live") || r.Tags.Contains(ReadyTag),
            ResponseWriter = WriteHealthJson,
        }).AllowAnonymous();

        return app;
    }

    private static readonly JsonSerializerOptions HealthJson = new(JsonSerializerDefaults.Web) { WriteIndented = false };

    private static Task WriteHealthJson(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json";
        var payload = new
        {
            status = report.Status.ToString(),
            durationMs = report.TotalDuration.TotalMilliseconds,
            checks = report.Entries.Select(e => new
            {
                name = e.Key,
                status = e.Value.Status.ToString(),
                durationMs = e.Value.Duration.TotalMilliseconds,
                error = e.Value.Exception?.Message,
            }),
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(payload, HealthJson));
    }

    /// <summary>Reads a required connection string or fails fast with a clear message.</summary>
    public static string GetRequiredConnectionString(this IConfiguration configuration, string name) =>
        configuration.GetConnectionString(name)
        ?? throw new InvalidOperationException($"Connection string '{name}' is not configured.");
}
