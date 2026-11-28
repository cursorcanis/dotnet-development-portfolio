using Microsoft.AspNetCore.SignalR;
using ShipTrack.Contracts;
using ShipTrack.Tracking.Api.Domain;

namespace ShipTrack.Tracking.Api.Realtime;

public sealed record PositionUpdate(string TrackingNumber, double Latitude, double Longitude, double ProgressPercent, DateTimeOffset At);

public sealed record StatusUpdate(string TrackingNumber, ShipmentStatus Status, string Description, DateTimeOffset At);

/// <summary>Strongly typed client contract, so server code cannot misspell a method name.</summary>
public interface ITrackingClient
{
    Task PositionUpdated(PositionUpdate update);
    Task StatusChanged(StatusUpdate update);
}

/// <summary>
/// Anyone with a tracking number may follow that shipment (like a courier's public tracking page);
/// only dispatchers/admins may follow the whole fleet.
/// </summary>
public sealed class TrackingHub : Hub<ITrackingClient>
{
    public const string Path = "/hubs/tracking";
    public const string FleetGroup = "fleet";

    public Task Follow(string trackingNumber) =>
        Groups.AddToGroupAsync(Context.ConnectionId, Group(trackingNumber));

    public Task Unfollow(string trackingNumber) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(trackingNumber));

    public Task FollowFleet()
    {
        var user = Context.User;
        if (user is null || !(user.IsInRole(Roles.Dispatcher) || user.IsInRole(Roles.Admin)))
        {
            throw new HubException("Fleet view requires the Dispatcher role.");
        }
        return Groups.AddToGroupAsync(Context.ConnectionId, FleetGroup);
    }

    public static string Group(string trackingNumber) => $"shipment:{trackingNumber.ToUpperInvariant()}";
}

/// <summary>Pushes updates to followers of a shipment and to the fleet view.</summary>
public sealed class TrackingNotifier(IHubContext<TrackingHub, ITrackingClient> hub)
{
    public Task PositionAsync(Shipment s, GeoPoint p, DateTimeOffset at)
    {
        var update = new PositionUpdate(s.TrackingNumber, p.Latitude, p.Longitude, s.ProgressPercent, at);
        return hub.Clients.Groups(TrackingHub.Group(s.TrackingNumber), TrackingHub.FleetGroup).PositionUpdated(update);
    }

    public Task StatusAsync(string trackingNumber, TrackingEvent evt)
    {
        var update = new StatusUpdate(trackingNumber, evt.Status, evt.Description, evt.At);
        return hub.Clients.Groups(TrackingHub.Group(trackingNumber), TrackingHub.FleetGroup).StatusChanged(update);
    }
}
