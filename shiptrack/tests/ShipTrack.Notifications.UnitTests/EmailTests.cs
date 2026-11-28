using MassTransit;
using Microsoft.Extensions.Options;
using NSubstitute;
using ShipTrack.Contracts;
using ShipTrack.Notifications.Worker;

namespace ShipTrack.Notifications.UnitTests;

public class EmailTemplateTests
{
    private static OrderStatusChanged Changed(ShipmentStatus to, string? note = null) =>
        new(Guid.NewGuid(), "ST261128ABCDEFGH", "casey@example.com", ShipmentStatus.InTransit, to, note, DateTimeOffset.UtcNow);

    [Fact]
    public void Confirmation_contains_tracking_link()
    {
        var msg = EmailTemplates.OrderConfirmation(
            new OrderCreated(Guid.NewGuid(), "ST261128ABCDEFGH", "u", "casey@example.com", "Atlanta", "Chicago", DateTimeOffset.UtcNow),
            "http://localhost:3000/");

        Assert.Equal("casey@example.com", msg.To);
        Assert.Contains("ST261128ABCDEFGH", msg.Subject, StringComparison.Ordinal);
        Assert.Contains("http://localhost:3000/track/ST261128ABCDEFGH", msg.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public void User_supplied_text_is_html_encoded()
    {
        var msg = EmailTemplates.StatusUpdate(Changed(ShipmentStatus.Delivered, "<script>alert(1)</script>"), "http://x");

        Assert.NotNull(msg);
        Assert.DoesNotContain("<script>", msg.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", msg.HtmlBody, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ShipmentStatus.PickedUp, true)]
    [InlineData(ShipmentStatus.InTransit, false)] // too chatty to email
    [InlineData(ShipmentStatus.OutForDelivery, true)]
    [InlineData(ShipmentStatus.Delivered, true)]
    [InlineData(ShipmentStatus.Cancelled, true)]
    public void Only_customer_relevant_transitions_send_email(ShipmentStatus status, bool sends) =>
        Assert.Equal(sends, EmailTemplates.StatusUpdate(Changed(status), "http://x") is not null);
}

public class ConsumerTests
{
    [Fact]
    public async Task Status_consumer_sends_through_the_email_sender()
    {
        var sender = Substitute.For<IEmailSender>();
        var consumer = new OrderStatusEmailConsumer(sender, Options.Create(new NotificationOptions { TrackingBaseUrl = "http://x" }));
        var context = Substitute.For<ConsumeContext<OrderStatusChanged>>();
        context.Message.Returns(new OrderStatusChanged(Guid.NewGuid(), "ST261128ABCDEFGH", "c@x.com", ShipmentStatus.OutForDelivery, ShipmentStatus.Delivered, null, DateTimeOffset.UtcNow));

        await consumer.Consume(context);

        await sender.Received(1).SendAsync(Arg.Is<EmailMessage>(m => m.To == "c@x.com"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Status_consumer_skips_in_transit()
    {
        var sender = Substitute.For<IEmailSender>();
        var consumer = new OrderStatusEmailConsumer(sender, Options.Create(new NotificationOptions()));
        var context = Substitute.For<ConsumeContext<OrderStatusChanged>>();
        context.Message.Returns(new OrderStatusChanged(Guid.NewGuid(), "ST261128ABCDEFGH", "c@x.com", ShipmentStatus.PickedUp, ShipmentStatus.InTransit, null, DateTimeOffset.UtcNow));

        await consumer.Consume(context);

        await sender.DidNotReceiveWithAnyArgs().SendAsync(default!, TestContext.Current.CancellationToken);
    }
}
