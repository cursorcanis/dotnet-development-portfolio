using MongoDB.Driver;
using ShipTrack.Contracts;
using ShipTrack.Tracking.Api.Domain;

namespace ShipTrack.Tracking.Api.Data;

public sealed class ShipmentRepository(IMongoDatabase database)
{
    private static readonly ShipmentStatus[] ActiveStatuses =
        [ShipmentStatus.Pending, ShipmentStatus.PickedUp, ShipmentStatus.InTransit, ShipmentStatus.OutForDelivery];

    public IMongoCollection<Shipment> Collection { get; } = database.GetCollection<Shipment>("shipments");

    public async Task EnsureIndexesAsync(CancellationToken ct)
    {
        await Collection.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<Shipment>(Builders<Shipment>.IndexKeys.Ascending(s => s.Status)),
            new CreateIndexModel<Shipment>(Builders<Shipment>.IndexKeys.Ascending(s => s.CustomerId).Descending(s => s.CreatedAt)),
            new CreateIndexModel<Shipment>(Builders<Shipment>.IndexKeys.Ascending(s => s.OrderId), new CreateIndexOptions { Unique = true }),
        ], ct);
    }

    public Task<Shipment?> GetAsync(string trackingNumber, CancellationToken ct) =>
        Collection.Find(s => s.TrackingNumber == trackingNumber).FirstOrDefaultAsync(ct)!;

    public Task<List<Shipment>> GetActiveAsync(CancellationToken ct) =>
        Collection.Find(Builders<Shipment>.Filter.In(s => s.Status, ActiveStatuses))
            .SortByDescending(s => s.UpdatedAt)
            .Limit(500)
            .ToListAsync(ct);

    public Task<List<Shipment>> GetMovingAsync(CancellationToken ct) =>
        Collection.Find(s => s.Status == ShipmentStatus.InTransit || s.Status == ShipmentStatus.OutForDelivery).ToListAsync(ct);

    /// <summary>Insert-if-absent keeps the consumer idempotent under at-least-once delivery.</summary>
    public async Task<bool> TryInsertAsync(Shipment shipment, CancellationToken ct)
    {
        try
        {
            await Collection.InsertOneAsync(shipment, cancellationToken: ct);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    public Task AppendEventAsync(string trackingNumber, TrackingEvent evt, UpdateDefinition<Shipment>? extra, CancellationToken ct)
    {
        var update = Builders<Shipment>.Update
            .Push(s => s.Events, evt)
            .Set(s => s.UpdatedAt, evt.At);
        if (extra is not null)
        {
            update = Builders<Shipment>.Update.Combine(update, extra);
        }
        return Collection.UpdateOneAsync(s => s.TrackingNumber == trackingNumber, update, cancellationToken: ct);
    }

    public Task UpdatePositionAsync(string trackingNumber, GeoPoint point, double progress, DateTimeOffset at, CancellationToken ct) =>
        Collection.UpdateOneAsync(
            s => s.TrackingNumber == trackingNumber,
            Builders<Shipment>.Update
                .Set(s => s.CurrentPosition, point)
                .Set(s => s.ProgressPercent, progress)
                .Set(s => s.UpdatedAt, at),
            cancellationToken: ct);

    public Task SetWeatherAsync(string trackingNumber, WeatherSnapshot weather, CancellationToken ct) =>
        Collection.UpdateOneAsync(
            s => s.TrackingNumber == trackingNumber,
            Builders<Shipment>.Update.Set(s => s.DestinationWeather, weather),
            cancellationToken: ct);
}
