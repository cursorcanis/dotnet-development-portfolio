using System.ComponentModel.DataAnnotations;
using ShipTrack.Contracts;
using ShipTrack.Orders.Api.Domain;

namespace ShipTrack.Orders.Api.Endpoints;

public sealed record AddressDto(
    [property: Required, MaxLength(200)] string Line1,
    [property: Required, MaxLength(100)] string City,
    [property: Required, MaxLength(20)] string PostalCode,
    [property: Required, MaxLength(60)] string Country)
{
    public Address ToDomain() => new(Line1.Trim(), City.Trim(), PostalCode.Trim(), Country.Trim());

    public static AddressDto From(Address a) => new(a.Line1, a.City, a.PostalCode, a.Country);
}

public sealed record OrderItemDto(
    [property: Required, MaxLength(200)] string Description,
    [property: Range(1, 1000)] int Quantity,
    [property: Range(0.01, 1000)] decimal WeightKg);

public sealed record CreateOrderRequest(
    [property: Required] AddressDto Origin,
    [property: Required] AddressDto Destination,
    ServiceLevel ServiceLevel,
    [property: Required, MinLength(1)] List<OrderItemDto> Items);

public sealed record QuoteRequest(ServiceLevel ServiceLevel, [property: Range(0.01, 10000)] decimal WeightKg);

public sealed record QuoteResponse(ServiceLevel ServiceLevel, decimal WeightKg, decimal Price, int EstimatedTransitDays);

public sealed record UpdateStatusRequest(ShipmentStatus Status, [property: MaxLength(500)] string? Note);

public sealed record OrderSummary(
    Guid Id,
    string TrackingNumber,
    string CustomerName,
    string OriginCity,
    string DestinationCity,
    ServiceLevel ServiceLevel,
    ShipmentStatus Status,
    decimal Price,
    DateTimeOffset CreatedAt);

public sealed record StatusChangeDto(ShipmentStatus Status, string? Note, DateTimeOffset At);

public sealed record OrderDetails(
    Guid Id,
    string TrackingNumber,
    string CustomerId,
    string CustomerName,
    string CustomerEmail,
    AddressDto Origin,
    AddressDto Destination,
    ServiceLevel ServiceLevel,
    ShipmentStatus Status,
    decimal Price,
    decimal TotalWeightKg,
    IReadOnlyList<OrderItemDto> Items,
    IReadOnlyList<StatusChangeDto> History,
    IReadOnlyList<ShipmentStatus> AllowedNextStatuses,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string ETag)
{
    public static OrderDetails From(Order o) => new(
        o.Id,
        o.TrackingNumber,
        o.CustomerId,
        o.CustomerName,
        o.CustomerEmail,
        AddressDto.From(o.Origin),
        AddressDto.From(o.Destination),
        o.ServiceLevel,
        o.Status,
        o.Price,
        o.TotalWeightKg,
        [.. o.Items.Select(i => new OrderItemDto(i.Description, i.Quantity, i.WeightKg))],
        [.. o.History.OrderBy(h => h.At).Select(h => new StatusChangeDto(h.Status, h.Note, h.At))],
        [.. Enum.GetValues<ShipmentStatus>().Where(s => Order.CanTransition(o.Status, s))],
        o.CreatedAt,
        o.UpdatedAt,
        Convert.ToBase64String(o.RowVersion));
}

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public sealed record OrderStats(int Total, Dictionary<ShipmentStatus, int> ByStatus, decimal Revenue);
