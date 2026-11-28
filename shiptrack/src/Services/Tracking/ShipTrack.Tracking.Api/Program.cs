using MassTransit;
using ShipTrack.Messaging;
using ShipTrack.ServiceDefaults;
using ShipTrack.Tracking.Api.Data;
using ShipTrack.Tracking.Api.Endpoints;
using ShipTrack.Tracking.Api.Integrations;
using ShipTrack.Tracking.Api.Messaging;
using ShipTrack.Tracking.Api.Realtime;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("MassTransit", MongoSetup.ActivitySource);
builder.AddOpenApiDefaults();
builder.AddShipTrackJwtAuthentication();
builder.Services.AddValidation();
builder.AddTrackingMongo();

builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);

// Third-party integrations. Set Integrations__Offline=true to run with no internet access.
var userAgent = builder.Configuration["Integrations:UserAgent"] ?? "ShipTrack-Portfolio/1.0 (+https://github.com/cursorcanis/dotnet-development-portfolio)";
if (builder.Configuration.GetValue<bool>("Integrations:Offline"))
{
    builder.Services.AddSingleton<IGeocodingClient, OfflineGeocodingClient>();
}
else
{
    builder.Services.AddHttpClient<IGeocodingClient, NominatimGeocodingClient>(c =>
    {
        c.BaseAddress = new Uri(builder.Configuration["Integrations:NominatimBaseUrl"] ?? "https://nominatim.openstreetmap.org/");
        c.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
    });
}
builder.Services.AddHttpClient<IWeatherClient, OpenMeteoWeatherClient>(c =>
{
    c.BaseAddress = new Uri(builder.Configuration["Integrations:OpenMeteoBaseUrl"] ?? "https://api.open-meteo.com/");
    c.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
});

builder.Services.AddSignalR();
builder.Services.AddSingleton<TrackingNotifier>();
builder.Services.Configure<SimulatorOptions>(builder.Configuration.GetSection("Simulator"));
builder.Services.AddHostedService<DeliverySimulator>();

builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<OrderCreatedConsumer>();
    x.AddConsumer<OrderStatusChangedConsumer>();
    x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("tracking", false));

    x.AddConfigureEndpointsCallback((_, _, cfg) =>
        cfg.UseMessageRetry(r => r.Intervals(500, 1000, 2000, 5000, 10000)));

    x.UsingShipTrackTransport(builder.Configuration);
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();

app.MapOpenApiDefaults("ShipTrack Tracking API");
app.MapDefaultEndpoints();
app.MapTrackingEndpoints();
app.MapHub<TrackingHub>(TrackingHub.Path).AllowAnonymous();

await app.Services.GetRequiredService<ShipmentRepository>().EnsureIndexesAsync(CancellationToken.None);

await app.RunAsync();

/// <summary>Exposed for WebApplicationFactory-based tests.</summary>
public partial class Program;
