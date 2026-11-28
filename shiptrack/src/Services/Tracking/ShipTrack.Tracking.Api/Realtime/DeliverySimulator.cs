using ShipTrack.Contracts;
using ShipTrack.Tracking.Api.Data;
using ShipTrack.Tracking.Api.Domain;

namespace ShipTrack.Tracking.Api.Realtime;

public sealed class SimulatorOptions
{
    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 5;

    /// <summary>Percent of the route covered per tick.</summary>
    public double StepPercent { get; set; } = 3;
}

/// <summary>
/// Demo-only background service that "drives" moving shipments along their route so the live map has something to show.
/// In production this data would come from courier handheld devices posting checkpoints.
/// </summary>
public sealed class DeliverySimulator(
    ShipmentRepository shipments,
    TrackingNotifier notifier,
    Microsoft.Extensions.Options.IOptions<SimulatorOptions> options,
    TimeProvider clock,
    ILogger<DeliverySimulator> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value;
        if (!opts.Enabled)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(opts.IntervalSeconds), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                foreach (var s in await shipments.GetMovingAsync(stoppingToken))
                {
                    // In transit: stop at 90% (the destination hub). Out for delivery: stop just short of the door.
                    var cap = s.Status == ShipmentStatus.InTransit ? 90 : 99;
                    var floor = s.Status == ShipmentStatus.OutForDelivery ? 90 : 0;
                    var next = Math.Clamp(Math.Max(s.ProgressPercent, floor) + opts.StepPercent, 0, cap);
                    if (Math.Abs(next - s.ProgressPercent) < 0.01)
                    {
                        continue;
                    }

                    var point = GeoPoint.Lerp(s.Origin.Point, s.Destination.Point, next / 100);
                    var now = clock.GetUtcNow();
                    await shipments.UpdatePositionAsync(s.TrackingNumber, point, next, now, stoppingToken);
                    s.ProgressPercent = next;
                    await notifier.PositionAsync(s, point, now);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Simulator tick failed");
            }
        }
    }
}
