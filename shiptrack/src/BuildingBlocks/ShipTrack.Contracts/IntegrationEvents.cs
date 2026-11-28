namespace ShipTrack.Contracts;

/// <summary>Published by the Orders service when a customer books a shipment.</summary>
public sealed record OrderCreated(
    Guid OrderId,
    string TrackingNumber,
    string CustomerId,
    string CustomerEmail,
    string OriginAddress,
    string DestinationAddress,
    DateTimeOffset CreatedAt);

/// <summary>Published by the Orders service whenever an order moves through its lifecycle.</summary>
public sealed record OrderStatusChanged(
    Guid OrderId,
    string TrackingNumber,
    string CustomerEmail,
    ShipmentStatus PreviousStatus,
    ShipmentStatus NewStatus,
    string? Note,
    DateTimeOffset ChangedAt);

/// <summary>Published by the Tracking service when a shipment's position changes.</summary>
public sealed record ShipmentLocationUpdated(
    string TrackingNumber,
    double Latitude,
    double Longitude,
    DateTimeOffset At);
