using MassTransit;
using ShipTrack.Messaging;
using ShipTrack.Notifications.Worker;
using ShipTrack.ServiceDefaults;

// A worker with a minimal HTTP host, so container orchestrators can probe /health/* like any other service.
var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults("MassTransit");
builder.Services.Configure<SmtpOptions>(builder.Configuration.GetSection("Smtp"));
builder.Services.Configure<NotificationOptions>(builder.Configuration.GetSection("Notifications"));
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();

builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<OrderCreatedEmailConsumer>();
    x.AddConsumer<OrderStatusEmailConsumer>();
    x.SetEndpointNameFormatter(new KebabCaseEndpointNameFormatter("notifications", false));

    // Transient SMTP failures: exponential retry; anything still failing lands in the *_error queue for inspection/replay.
    x.AddConfigureEndpointsCallback((_, _, cfg) =>
        cfg.UseMessageRetry(r => r.Exponential(5, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2))));

    x.UsingShipTrackTransport(builder.Configuration);
});

var app = builder.Build();
app.MapDefaultEndpoints();
await app.RunAsync();
