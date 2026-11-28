using MassTransit;
using ShipTrack.Contracts;

namespace ShipTrack.Notifications.Worker;

public sealed class NotificationOptions
{
    /// <summary>Public frontend URL used in email links.</summary>
    public string TrackingBaseUrl { get; set; } = "http://localhost:3000";
}

public sealed class OrderCreatedEmailConsumer(IEmailSender email, Microsoft.Extensions.Options.IOptions<NotificationOptions> options)
    : IConsumer<OrderCreated>
{
    public Task Consume(ConsumeContext<OrderCreated> context) =>
        string.IsNullOrWhiteSpace(context.Message.CustomerEmail)
            ? Task.CompletedTask
            : email.SendAsync(EmailTemplates.OrderConfirmation(context.Message, options.Value.TrackingBaseUrl), context.CancellationToken);
}

public sealed class OrderStatusEmailConsumer(IEmailSender email, Microsoft.Extensions.Options.IOptions<NotificationOptions> options)
    : IConsumer<OrderStatusChanged>
{
    public Task Consume(ConsumeContext<OrderStatusChanged> context)
    {
        var message = EmailTemplates.StatusUpdate(context.Message, options.Value.TrackingBaseUrl);
        return message is null || string.IsNullOrWhiteSpace(message.To)
            ? Task.CompletedTask
            : email.SendAsync(message, context.CancellationToken);
    }
}
