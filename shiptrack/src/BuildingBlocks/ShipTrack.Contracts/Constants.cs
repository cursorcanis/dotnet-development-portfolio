using System.Text.Json.Serialization;

namespace ShipTrack.Contracts;

/// <summary>Lifecycle of a shipment, shared by Orders, Tracking and Notifications.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ShipmentStatus>))]
public enum ShipmentStatus
{
    Pending = 0,
    PickedUp = 1,
    InTransit = 2,
    OutForDelivery = 3,
    Delivered = 4,
    Cancelled = 5,
}

/// <summary>Role names issued in JWTs by the Identity service.</summary>
public static class Roles
{
    public const string Customer = "Customer";
    public const string Dispatcher = "Dispatcher";
    public const string Admin = "Admin";
}

/// <summary>Authorization policy names shared by all APIs.</summary>
public static class Policies
{
    /// <summary>Dispatchers and admins can manage any shipment.</summary>
    public const string Operations = "Operations";

    /// <summary>Admin-only endpoints.</summary>
    public const string AdminOnly = "AdminOnly";
}
