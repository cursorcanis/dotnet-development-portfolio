using MassTransit;
using Microsoft.Extensions.Configuration;

namespace ShipTrack.Messaging;

public static class MessagingExtensions
{
    /// <summary>
    /// Chooses the broker from <c>Messaging:Transport</c>:
    /// <list type="bullet">
    ///   <item><c>RabbitMq</c> (default) — docker-compose / Kubernetes, connection string <c>RabbitMq</c>.</item>
    ///   <item><c>AzureServiceBus</c> — Azure deployment, connection string <c>ServiceBus</c>.</item>
    ///   <item><c>InMemory</c> — integration tests and running a single service without a broker.</item>
    /// </list>
    /// The consumers and publishers stay identical; only this line differs per environment.
    /// </summary>
    public static void UsingShipTrackTransport(this IBusRegistrationConfigurator bus, IConfiguration configuration)
    {
        var transport = configuration["Messaging:Transport"] ?? "RabbitMq";

        switch (transport)
        {
            case "InMemory":
                bus.UsingInMemory((ctx, cfg) => cfg.ConfigureEndpoints(ctx));
                break;

            case "AzureServiceBus":
                bus.UsingAzureServiceBus((ctx, cfg) =>
                {
                    cfg.Host(Required(configuration, "ServiceBus"));
                    cfg.ConfigureEndpoints(ctx);
                });
                break;

            case "RabbitMq":
                bus.UsingRabbitMq((ctx, cfg) =>
                {
                    cfg.Host(new Uri(Required(configuration, "RabbitMq")));
                    cfg.ConfigureEndpoints(ctx);
                });
                break;

            default:
                throw new InvalidOperationException($"Unknown Messaging:Transport '{transport}'. Use RabbitMq, AzureServiceBus or InMemory.");
        }
    }

    private static string Required(IConfiguration configuration, string name) =>
        configuration.GetConnectionString(name)
        ?? throw new InvalidOperationException($"Connection string '{name}' is required for the selected transport.");
}
