using System.ComponentModel.DataAnnotations;
using MassTransit;
using Microsoft.AspNetCore.Http.HttpResults;
using ShipTrack.Contracts;
using ShipTrack.Tracking.Api.Data;
using ShipTrack.Tracking.Api.Domain;
using ShipTrack.Tracking.Api.Integrations;
using ShipTrack.Tracking.Api.Realtime;

namespace ShipTrack.Tracking.Api.Endpoints;

/// <summary>Public view: never exposes the customer id.</summary>
public sealed record ShipmentView(
    string TrackingNumber,
    ShipmentStatus Status,
    Place Origin,
    Place Destination,
    GeoPoint? CurrentPosition,
    double ProgressPercent,
    double DistanceKm,
    WeatherSnapshot? DestinationWeather,
    IReadOnlyList<TrackingEvent> Events,
    DateTimeOffset UpdatedAt)
{
    public static ShipmentView From(Shipment s) => new(
        s.TrackingNumber, s.Status, s.Origin, s.Destination, s.CurrentPosition, s.ProgressPercent,
        Math.Round(s.DistanceKm, 1), s.DestinationWeather,
        [.. s.Events.OrderByDescending(e => e.At)], s.UpdatedAt);
}

public sealed record CheckpointRequest(
    [property: Range(-90, 90)] double Latitude,
    [property: Range(-180, 180)] double Longitude,
    [property: Required, MaxLength(200)] string Description);

public static class TrackingEndpoints
{
    public static RouteGroupBuilder MapTrackingEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tracking").WithTags("Tracking");

        group.MapGet("/{trackingNumber}", GetAsync).AllowAnonymous();
        group.MapGet("/{trackingNumber}/weather", RefreshWeatherAsync).AllowAnonymous();
        group.MapGet("/active", ActiveAsync).RequireAuthorization(Policies.Operations);
        group.MapPost("/{trackingNumber}/checkpoints", AddCheckpointAsync).RequireAuthorization(Policies.Operations);

        return group;
    }

    private static async Task<Results<Ok<ShipmentView>, NotFound>> GetAsync(string trackingNumber, ShipmentRepository shipments, CancellationToken ct)
    {
        var s = await shipments.GetAsync(trackingNumber.ToUpperInvariant(), ct);
        return s is null ? TypedResults.NotFound() : TypedResults.Ok(ShipmentView.From(s));
    }

    private static async Task<Results<Ok<WeatherSnapshot>, NotFound, StatusCodeHttpResult>> RefreshWeatherAsync(
        string trackingNumber, ShipmentRepository shipments, IWeatherClient weather, CancellationToken ct)
    {
        var s = await shipments.GetAsync(trackingNumber.ToUpperInvariant(), ct);
        if (s is null)
        {
            return TypedResults.NotFound();
        }

        var snapshot = await weather.GetCurrentAsync(s.Destination.Point, ct);
        if (snapshot is null)
        {
            // Upstream provider unavailable: say so explicitly instead of returning stale data as fresh.
            return TypedResults.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        await shipments.SetWeatherAsync(s.TrackingNumber, snapshot, ct);
        return TypedResults.Ok(snapshot);
    }

    private static async Task<Ok<List<ShipmentView>>> ActiveAsync(ShipmentRepository shipments, CancellationToken ct) =>
        TypedResults.Ok((await shipments.GetActiveAsync(ct)).Select(ShipmentView.From).ToList());

    private static async Task<Results<Accepted, NotFound>> AddCheckpointAsync(
        string trackingNumber,
        CheckpointRequest request,
        ShipmentRepository shipments,
        TrackingNotifier notifier,
        IPublishEndpoint publisher,
        TimeProvider clock,
        CancellationToken ct)
    {
        var s = await shipments.GetAsync(trackingNumber.ToUpperInvariant(), ct);
        if (s is null)
        {
            return TypedResults.NotFound();
        }

        var now = clock.GetUtcNow();
        var point = new GeoPoint(request.Latitude, request.Longitude);
        var evt = new TrackingEvent(s.Status, request.Description, point, now);
        await shipments.AppendEventAsync(s.TrackingNumber, evt, MongoDB.Driver.Builders<Shipment>.Update.Set(x => x.CurrentPosition, point), ct);

        await notifier.StatusAsync(s.TrackingNumber, evt);
        await notifier.PositionAsync(s, point, now);
        await publisher.Publish(new ShipmentLocationUpdated(s.TrackingNumber, point.Latitude, point.Longitude, now), ct);

        return TypedResults.Accepted($"/api/tracking/{s.TrackingNumber}");
    }
}
