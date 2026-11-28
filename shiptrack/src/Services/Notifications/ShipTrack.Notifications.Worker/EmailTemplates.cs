using System.Net;
using ShipTrack.Contracts;

namespace ShipTrack.Notifications.Worker;

/// <summary>Builds customer-facing emails. All dynamic values are HTML-encoded.</summary>
public static class EmailTemplates
{
    public static EmailMessage OrderConfirmation(OrderCreated e, string trackingBaseUrl) => new(
        e.CustomerEmail,
        $"Your ShipTrack order {e.TrackingNumber} is booked",
        Layout(
            "Thanks for shipping with ShipTrack!",
            $"""
            <p>We've booked your shipment from <strong>{Enc(e.OriginAddress)}</strong>
            to <strong>{Enc(e.DestinationAddress)}</strong>.</p>
            <p>Tracking number: <code>{Enc(e.TrackingNumber)}</code></p>
            """,
            TrackLink(trackingBaseUrl, e.TrackingNumber)));

    /// <summary>Returns null for transitions the customer does not need an email for.</summary>
    public static EmailMessage? StatusUpdate(OrderStatusChanged e, string trackingBaseUrl)
    {
        var (headline, body) = e.NewStatus switch
        {
            ShipmentStatus.PickedUp => ("Your parcel has been picked up", "The courier has collected your parcel."),
            ShipmentStatus.OutForDelivery => ("Out for delivery today", "Your parcel is on the delivery vehicle and will arrive today."),
            ShipmentStatus.Delivered => ("Delivered!", "Your parcel has been delivered."),
            ShipmentStatus.Cancelled => ("Shipment cancelled", "Your shipment has been cancelled."),
            _ => (null, null),
        };
        if (headline is null)
        {
            return null;
        }

        var note = string.IsNullOrWhiteSpace(e.Note) ? string.Empty : $"<p><em>{Enc(e.Note)}</em></p>";
        return new EmailMessage(
            e.CustomerEmail,
            $"{headline} — {e.TrackingNumber}",
            Layout(headline, $"<p>{body}</p>{note}", TrackLink(trackingBaseUrl, e.TrackingNumber)));
    }

    private static string TrackLink(string baseUrl, string trackingNumber) =>
        $"""<p><a href="{Enc(baseUrl.TrimEnd('/'))}/track/{Uri.EscapeDataString(trackingNumber)}">Track your shipment</a></p>""";

    private static string Layout(string title, string content, string footer) =>
        $"""
        <div style="font-family:Segoe UI,Arial,sans-serif;max-width:560px;margin:auto">
          <h2 style="color:#0f4c81">{Enc(title)}</h2>
          {content}
          {footer}
          <hr/><small>ShipTrack portfolio demo — no real parcels were harmed.</small>
        </div>
        """;

    private static string Enc(string value) => WebUtility.HtmlEncode(value);
}
