using MassTransit;
using MongoDB.Driver;
using ShipTrack.Contracts;
using ShipTrack.Tracking.Api.Data;
using ShipTrack.Tracking.Api.Domain;
using ShipTrack.Tracking.Api.Integrations;
using ShipTrack.Tracking.Api.Realtime;

namespace ShipTrack.Tracking.Api.Messaging;

/// <summary>Creates the tracking document and enriches it with coordinates and destination weather.</summary>
public sealed class OrderCreatedConsumer(
    ShipmentRepository shipments,
    IGeocodingClient geocoder,
    IWeatherClient weather,
    ILogger<OrderCreatedConsumer> logger) : IConsumer<OrderCreated>
{
    public async Task Consume(ConsumeContext<OrderCreated> context)
    {
        var msg = context.Message;
        var ct = context.CancellationToken;

        var origin = await geocoder.GeocodeAsync(msg.OriginAddress, ct) ?? await new OfflineGeocodingClient().GeocodeAsync(msg.OriginAddress, ct);
        var destination = await geocoder.GeocodeAsync(msg.DestinationAddress, ct) ?? await new OfflineGeocodingClient().GeocodeAsync(msg.DestinationAddress, ct);

        var shipment = new Shipment
        {
            TrackingNumber = msg.TrackingNumber,
            OrderId = msg.OrderId,
            CustomerId = msg.CustomerId,
            Origin = new Place(msg.OriginAddress, origin!),
            Destination = new Place(msg.DestinationAddress, destination!),
            Status = ShipmentStatus.Pending,
            CurrentPosition = origin,
            CreatedAt = msg.CreatedAt,
            UpdatedAt = msg.CreatedAt,
            Events = [new TrackingEvent(ShipmentStatus.Pending, "Shipment registered, awaiting pickup", origin, msg.CreatedAt)],
            DestinationWeather = await weather.GetCurrentAsync(destination!, ct),
        };

        if (await shipments.TryInsertAsync(shipment, ct))
        {
            logger.LogInformation("Tracking started for {TrackingNumber} ({Km:F0} km)", shipment.TrackingNumber, shipment.DistanceKm);
        }
    }
}

/// <summary>Mirrors order status into the tracking timeline and moves the map pin at key milestones.</summary>
public sealed class OrderStatusChangedConsumer(
    ShipmentRepository shipments,
    TrackingNotifier notifier) : IConsumer<OrderStatusChanged>
{
    public async Task Consume(ConsumeContext<OrderStatusChanged> context)
    {
        var msg = context.Message;
        var ct = context.CancellationToken;
        var shipment = await shipments.GetAsync(msg.TrackingNumber, ct);
        if (shipment is null)
        {
            // OrderCreated may still be in flight; let MassTransit's retry policy redeliver.
            throw new InvalidOperationException($"Shipment {msg.TrackingNumber} not found yet.");
        }
        if (shipment.Events.Any(e => e.Status == msg.NewStatus && e.At == msg.ChangedAt))
        {
            return; // duplicate delivery
        }

        GeoPoint? point = msg.NewStatus switch
        {
            ShipmentStatus.PickedUp => shipment.Origin.Point,
            ShipmentStatus.Delivered => shipment.Destination.Point,
            _ => shipment.CurrentPosition,
        };
        var progress = msg.NewStatus switch
        {
            ShipmentStatus.Delivered => 100,
            ShipmentStatus.PickedUp => 0,
            _ => shipment.ProgressPercent,
        };

        var evt = new TrackingEvent(msg.NewStatus, Describe(msg.NewStatus, msg.Note), point, msg.ChangedAt);
        var extra = Builders<Shipment>.Update
            .Set(s => s.Status, msg.NewStatus)
            .Set(s => s.ProgressPercent, progress)
            .Set(s => s.CurrentPosition, point);
        await shipments.AppendEventAsync(msg.TrackingNumber, evt, extra, ct);

        shipment.ProgressPercent = progress;
        await notifier.StatusAsync(msg.TrackingNumber, evt);
        if (point is not null)
        {
            await notifier.PositionAsync(shipment, point, msg.ChangedAt);
        }
    }

    internal static string Describe(ShipmentStatus status, string? note)
    {
        var text = status switch
        {
            ShipmentStatus.PickedUp => "Picked up by courier",
            ShipmentStatus.InTransit => "In transit to destination hub",
            ShipmentStatus.OutForDelivery => "Out for delivery",
            ShipmentStatus.Delivered => "Delivered",
            ShipmentStatus.Cancelled => "Shipment cancelled",
            _ => status.ToString(),
        };
        return string.IsNullOrWhiteSpace(note) ? text : $"{text} — {note}";
    }
}
