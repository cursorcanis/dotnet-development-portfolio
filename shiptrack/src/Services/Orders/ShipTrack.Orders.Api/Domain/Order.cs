using ShipTrack.Contracts;

namespace ShipTrack.Orders.Api.Domain;

public enum ServiceLevel
{
    Standard = 0,
    Express = 1,
    Overnight = 2,
}

/// <summary>A business rule was violated; mapped to HTTP 409/422 by the endpoints.</summary>
public sealed class DomainException(string message) : Exception(message);

public sealed record Address(string Line1, string City, string PostalCode, string Country)
{
    public override string ToString() => $"{Line1}, {City} {PostalCode}, {Country}";
}

public sealed class OrderItem
{
    public int Id { get; private set; }
    public string Description { get; private set; } = string.Empty;
    public int Quantity { get; private set; }
    public decimal WeightKg { get; private set; }

    private OrderItem() { }

    public OrderItem(string description, int quantity, decimal weightKg)
    {
        if (quantity <= 0)
        {
            throw new DomainException("Quantity must be positive.");
        }
        if (weightKg <= 0)
        {
            throw new DomainException("Weight must be positive.");
        }
        Description = description;
        Quantity = quantity;
        WeightKg = weightKg;
    }
}

public sealed class StatusChange
{
    public int Id { get; private set; }
    public ShipmentStatus Status { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset At { get; private set; }

    private StatusChange() { }

    public StatusChange(ShipmentStatus status, string? note, DateTimeOffset at)
    {
        Status = status;
        Note = note;
        At = at;
    }
}

/// <summary>Aggregate root. All state changes go through methods so invariants live in one place.</summary>
public sealed class Order
{
    private static readonly Dictionary<ShipmentStatus, ShipmentStatus[]> AllowedTransitions = new()
    {
        [ShipmentStatus.Pending] = [ShipmentStatus.PickedUp, ShipmentStatus.Cancelled],
        [ShipmentStatus.PickedUp] = [ShipmentStatus.InTransit, ShipmentStatus.Cancelled],
        [ShipmentStatus.InTransit] = [ShipmentStatus.OutForDelivery],
        // A failed delivery attempt sends the parcel back into the network.
        [ShipmentStatus.OutForDelivery] = [ShipmentStatus.Delivered, ShipmentStatus.InTransit],
        [ShipmentStatus.Delivered] = [],
        [ShipmentStatus.Cancelled] = [],
    };

    private readonly List<OrderItem> _items = [];
    private readonly List<StatusChange> _history = [];

    public Guid Id { get; private set; }
    public string TrackingNumber { get; private set; } = string.Empty;
    public string CustomerId { get; private set; } = string.Empty;
    public string CustomerEmail { get; private set; } = string.Empty;
    public string CustomerName { get; private set; } = string.Empty;
    public Address Origin { get; private set; } = null!;
    public Address Destination { get; private set; } = null!;
    public ServiceLevel ServiceLevel { get; private set; }
    public ShipmentStatus Status { get; private set; }
    public decimal Price { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>SQL Server rowversion for optimistic concurrency.</summary>
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyList<OrderItem> Items => _items;
    public IReadOnlyList<StatusChange> History => _history;
    public decimal TotalWeightKg => _items.Sum(i => i.WeightKg * i.Quantity);

    private Order() { }

    public static Order Create(
        string trackingNumber,
        string customerId,
        string customerEmail,
        string customerName,
        Address origin,
        Address destination,
        ServiceLevel serviceLevel,
        IEnumerable<OrderItem> items,
        DateTimeOffset now)
    {
        var order = new Order
        {
            Id = Guid.CreateVersion7(),
            TrackingNumber = trackingNumber,
            CustomerId = customerId,
            CustomerEmail = customerEmail,
            CustomerName = customerName,
            Origin = origin,
            Destination = destination,
            ServiceLevel = serviceLevel,
            Status = ShipmentStatus.Pending,
            CreatedAt = now,
            UpdatedAt = now,
        };
        order._items.AddRange(items);
        if (order._items.Count == 0)
        {
            throw new DomainException("An order needs at least one item.");
        }
        order.Price = PricingCalculator.Calculate(serviceLevel, order.TotalWeightKg);
        order._history.Add(new StatusChange(ShipmentStatus.Pending, "Order booked", now));
        return order;
    }

    public static bool CanTransition(ShipmentStatus from, ShipmentStatus to) =>
        AllowedTransitions.TryGetValue(from, out var next) && next.Contains(to);

    /// <summary>Moves the order to <paramref name="next"/>; returns the event to publish.</summary>
    public OrderStatusChanged ChangeStatus(ShipmentStatus next, string? note, DateTimeOffset now)
    {
        if (!CanTransition(Status, next))
        {
            throw new DomainException($"Cannot move an order from {Status} to {next}.");
        }

        var previous = Status;
        Status = next;
        UpdatedAt = now;
        _history.Add(new StatusChange(next, note, now));
        return new OrderStatusChanged(Id, TrackingNumber, CustomerEmail, previous, next, note, now);
    }

    public bool IsOwnedBy(string userId) => string.Equals(CustomerId, userId, StringComparison.Ordinal);
}
