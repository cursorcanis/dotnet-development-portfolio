using MassTransit;
using Microsoft.EntityFrameworkCore;
using ShipTrack.Orders.Api.Data;
using ShipTrack.Messaging;
using ShipTrack.Orders.Api.Endpoints;
using ShipTrack.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("MassTransit");
builder.AddOpenApiDefaults();
builder.AddShipTrackJwtAuthentication();
builder.Services.AddValidation();

var sqlConnection = builder.Configuration.GetRequiredConnectionString("OrdersDb");
builder.Services.AddDbContext<OrdersDbContext>(o =>
    o.UseSqlServer(sqlConnection, sql => sql.EnableRetryOnFailure()));

var health = builder.Services.AddHealthChecks()
    .AddSqlServer(sqlConnection, name: "sqlserver", tags: [ServiceDefaultsExtensions.ReadyTag]);

// HybridCache = in-process L1 + Redis L2 (when configured) with stampede protection and tag invalidation.
var redis = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redis))
{
    builder.Services.AddStackExchangeRedisCache(o =>
    {
        o.Configuration = redis;
        o.InstanceName = "shiptrack:orders:";
    });
    health.AddRedis(redis, name: "redis", tags: [ServiceDefaultsExtensions.ReadyTag]);
}
builder.Services.AddHybridCache();

builder.Services.AddMassTransit(x =>
{
    x.AddEntityFrameworkOutbox<OrdersDbContext>(o =>
    {
        o.UseSqlServer();
        o.UseBusOutbox();
        o.QueryDelay = TimeSpan.FromSeconds(1);
    });

    // RabbitMQ locally, Azure Service Bus in Azure, in-memory in integration tests.
    x.UsingShipTrackTransport(builder.Configuration);
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<OrdersMetrics>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApiDefaults("ShipTrack Orders API");
app.MapDefaultEndpoints();
app.MapOrderEndpoints();

if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<OrdersDbContext>().Database.MigrateAsync();
}

await app.RunAsync();

/// <summary>Exposed for WebApplicationFactory-based tests.</summary>
public partial class Program;
