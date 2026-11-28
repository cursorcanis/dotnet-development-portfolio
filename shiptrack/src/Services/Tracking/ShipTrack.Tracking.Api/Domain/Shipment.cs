using MongoDB.Bson.Serialization.Attributes;
using ShipTrack.Contracts;

namespace ShipTrack.Tracking.Api.Domain;

public sealed record GeoPoint(double Latitude, double Longitude)
{
    /// <summary>Linear interpolation is accurate enough for a demo-scale map animation.</summary>
    public static GeoPoint Lerp(GeoPoint from, GeoPoint to, double fraction)
    {
        var t = Math.Clamp(fraction, 0, 1);
        return new GeoPoint(
            from.Latitude + ((to.Latitude - from.Latitude) * t),
            from.Longitude + ((to.Longitude - from.Longitude) * t));
    }

    /// <summary>Great-circle distance in kilometres (haversine).</summary>
    public double DistanceKmTo(GeoPoint other)
    {
        const double R = 6371;
        var dLat = ToRad(other.Latitude - Latitude);
        var dLon = ToRad(other.Longitude - Longitude);
        var a = (Math.Sin(dLat / 2) * Math.Sin(dLat / 2)) +
                (Math.Cos(ToRad(Latitude)) * Math.Cos(ToRad(other.Latitude)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2));
        return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double ToRad(double deg) => deg * Math.PI / 180;
}

public sealed record Place(string Address, GeoPoint Point);

public sealed record TrackingEvent(ShipmentStatus Status, string Description, GeoPoint? Point, DateTimeOffset At);

public enum DelayRisk
{
    Low,
    Medium,
    High,
}

public sealed record WeatherSnapshot(
    double TemperatureC,
    double WindKph,
    double PrecipitationMm,
    int WeatherCode,
    string Summary,
    DelayRisk DelayRisk,
    DateTimeOffset FetchedAt);

/// <summary>Document stored in the <c>shipments</c> collection, keyed by tracking number.</summary>
public sealed class Shipment
{
    [BsonId] public required string TrackingNumber { get; init; }
    public Guid OrderId { get; init; }
    public required string CustomerId { get; init; }
    public required Place Origin { get; init; }
    public required Place Destination { get; init; }
    public ShipmentStatus Status { get; set; }
    public GeoPoint? CurrentPosition { get; set; }
    public double ProgressPercent { get; set; }
    public WeatherSnapshot? DestinationWeather { get; set; }
    public List<TrackingEvent> Events { get; init; } = [];
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; set; }

    public double DistanceKm => Origin.Point.DistanceKmTo(Destination.Point);
}
