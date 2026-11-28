using System.Diagnostics.Metrics;
using System.Security.Claims;
using MassTransit;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using ShipTrack.Contracts;
using ShipTrack.Orders.Api.Data;
using ShipTrack.Orders.Api.Domain;

namespace ShipTrack.Orders.Api.Endpoints;

/// <summary>Custom business metrics, exported via OpenTelemetry under the "ShipTrack.Orders" meter.</summary>
public sealed class OrdersMetrics
{
    public const string MeterName = "ShipTrack.Orders";
    private readonly Counter<long> _created;
    private readonly Counter<long> _statusChanges;

    public OrdersMetrics(IMeterFactory meters)
    {
        var meter = meters.Create(MeterName);
        _created = meter.CreateCounter<long>("shiptrack.orders.created", description: "Orders booked");
        _statusChanges = meter.CreateCounter<long>("shiptrack.orders.status_changes", description: "Order status transitions");
    }

    public void OrderCreated(ServiceLevel level) => _created.Add(1, new KeyValuePair<string, object?>("service_level", level.ToString()));

    public void StatusChanged(ShipmentStatus to) => _statusChanges.Add(1, new KeyValuePair<string, object?>("status", to.ToString()));
}

public static class OrderEndpoints
{
    private const string CacheTag = "orders";
    private static readonly HybridCacheEntryOptions ListCache = new() { Expiration = TimeSpan.FromSeconds(30), LocalCacheExpiration = TimeSpan.FromSeconds(10) };
    private static readonly HybridCacheEntryOptions DetailCache = new() { Expiration = TimeSpan.FromMinutes(5), LocalCacheExpiration = TimeSpan.FromSeconds(30) };

    public static RouteGroupBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/orders").WithTags("Orders").RequireAuthorization();

        group.MapGet("/", ListAsync).WithName("ListOrders");
        group.MapGet("/stats", StatsAsync);
        group.MapGet("/{id:guid}", GetAsync).WithName("GetOrder");
        group.MapPost("/", CreateAsync);
        group.MapPost("/quote", Quote).AllowAnonymous();
        group.MapPatch("/{id:guid}/status", UpdateStatusAsync).RequireAuthorization(Policies.Operations);
        group.MapPost("/{id:guid}/cancel", CancelAsync);

        return group;
    }

    private static bool IsOperations(ClaimsPrincipal user) => user.IsInRole(Roles.Dispatcher) || user.IsInRole(Roles.Admin);

    private static string UserId(ClaimsPrincipal user) => user.FindFirstValue("sub") ?? string.Empty;

    /// <summary>Paged, filterable list. Customers only ever see their own orders.</summary>
    private static async Task<Ok<PagedResult<OrderSummary>>> ListAsync(
        ClaimsPrincipal user,
        OrdersDbContext db,
        HybridCache cache,
        ShipmentStatus? status,
        string? search,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var scope = IsOperations(user) ? "all" : UserId(user);
        var key = $"orders:list:{scope}:{status}:{search?.Trim().ToUpperInvariant()}:{page}:{pageSize}";

        var result = await cache.GetOrCreateAsync(key, async token =>
        {
            var query = db.Orders.AsNoTracking();
            if (scope != "all")
            {
                query = query.Where(o => o.CustomerId == scope);
            }
            if (status is not null)
            {
                query = query.Where(o => o.Status == status);
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(o =>
                    o.TrackingNumber.Contains(term) ||
                    o.CustomerName.Contains(term) ||
                    o.Destination.City.Contains(term));
            }

            var total = await query.CountAsync(token);
            var items = await query
                .OrderByDescending(o => o.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(o => new OrderSummary(
                    o.Id, o.TrackingNumber, o.CustomerName, o.Origin.City, o.Destination.City,
                    o.ServiceLevel, o.Status, o.Price, o.CreatedAt))
                .ToListAsync(token);

            return new PagedResult<OrderSummary>(items, page, pageSize, total);
        }, ListCache, [CacheTag], ct);

        return TypedResults.Ok(result);
    }

    private static async Task<Ok<OrderStats>> StatsAsync(ClaimsPrincipal user, OrdersDbContext db, CancellationToken ct)
    {
        var query = db.Orders.AsNoTracking();
        if (!IsOperations(user))
        {
            var id = UserId(user);
            query = query.Where(o => o.CustomerId == id);
        }

        var groups = await query
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), Revenue = g.Sum(o => o.Price) })
            .ToListAsync(ct);

        var byStatus = Enum.GetValues<ShipmentStatus>().ToDictionary(s => s, s => groups.FirstOrDefault(g => g.Status == s)?.Count ?? 0);
        var revenue = groups.Where(g => g.Status != ShipmentStatus.Cancelled).Sum(g => g.Revenue);
        return TypedResults.Ok(new OrderStats(groups.Sum(g => g.Count), byStatus, revenue));
    }

    private static async Task<Results<Ok<OrderDetails>, NotFound>> GetAsync(
        Guid id, ClaimsPrincipal user, OrdersDbContext db, HybridCache cache, CancellationToken ct)
    {
        var details = await cache.GetOrCreateAsync($"orders:{id}", async token =>
        {
            var order = await db.Orders.AsNoTracking().SingleOrDefaultAsync(o => o.Id == id, token);
            return order is null ? null : OrderDetails.From(order);
        }, DetailCache, [CacheTag], ct);

        // Return 404 rather than 403 so customers cannot probe for other people's order ids.
        if (details is null || (!IsOperations(user) && details.CustomerId != UserId(user)))
        {
            return TypedResults.NotFound();
        }
        return TypedResults.Ok(details);
    }

    private static async Task<Created<OrderDetails>> CreateAsync(
        CreateOrderRequest request,
        ClaimsPrincipal user,
        OrdersDbContext db,
        IPublishEndpoint publisher,
        HybridCache cache,
        OrdersMetrics metrics,
        TimeProvider clock,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var order = Order.Create(
            TrackingNumberGenerator.Next(now),
            UserId(user),
            user.FindFirstValue("email") ?? string.Empty,
            user.FindFirstValue("name") ?? "Customer",
            request.Origin.ToDomain(),
            request.Destination.ToDomain(),
            request.ServiceLevel,
            request.Items.Select(i => new OrderItem(i.Description, i.Quantity, i.WeightKg)),
            now);

        db.Orders.Add(order);

        // Written to the outbox table in the same transaction; a background delivery service forwards it to RabbitMQ.
        await publisher.Publish(new OrderCreated(
            order.Id, order.TrackingNumber, order.CustomerId, order.CustomerEmail,
            order.Origin.ToString(), order.Destination.ToString(), now), ct);

        await db.SaveChangesAsync(ct);
        await cache.RemoveByTagAsync(CacheTag, ct);
        metrics.OrderCreated(order.ServiceLevel);

        return TypedResults.Created($"/api/orders/{order.Id}", OrderDetails.From(order));
    }

    private static Ok<QuoteResponse> Quote(QuoteRequest request) =>
        TypedResults.Ok(new QuoteResponse(
            request.ServiceLevel,
            request.WeightKg,
            PricingCalculator.Calculate(request.ServiceLevel, request.WeightKg),
            PricingCalculator.EstimatedTransitDays(request.ServiceLevel)));

    /// <summary>Dispatcher-only status change. Supports <c>If-Match</c> for optimistic concurrency.</summary>
    private static async Task<Results<Ok<OrderDetails>, NotFound, Conflict<ProblemDetails>, ProblemHttpResult>> UpdateStatusAsync(
        Guid id,
        UpdateStatusRequest request,
        [FromHeader(Name = "If-Match")] string? ifMatch,
        OrdersDbContext db,
        IPublishEndpoint publisher,
        HybridCache cache,
        OrdersMetrics metrics,
        TimeProvider clock,
        CancellationToken ct)
    {
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == id, ct);
        if (order is null)
        {
            return TypedResults.NotFound();
        }

        if (!string.IsNullOrWhiteSpace(ifMatch))
        {
            db.Entry(order).Property(o => o.RowVersion).OriginalValue = Convert.FromBase64String(ifMatch.Trim('"'));
        }

        try
        {
            var evt = order.ChangeStatus(request.Status, request.Note, clock.GetUtcNow());
            await publisher.Publish(evt, ct);
            await db.SaveChangesAsync(ct);
        }
        catch (DomainException ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: StatusCodes.Status422UnprocessableEntity);
        }
        catch (DbUpdateConcurrencyException)
        {
            return TypedResults.Conflict(new ProblemDetails
            {
                Title = "Order was modified by someone else",
                Detail = "Reload the order and try again.",
                Status = StatusCodes.Status409Conflict,
            });
        }

        await cache.RemoveByTagAsync(CacheTag, ct);
        metrics.StatusChanged(order.Status);
        return TypedResults.Ok(OrderDetails.From(order));
    }

    /// <summary>Customers may cancel their own order until it has been picked up.</summary>
    private static async Task<Results<Ok<OrderDetails>, NotFound, ProblemHttpResult>> CancelAsync(
        Guid id,
        ClaimsPrincipal user,
        OrdersDbContext db,
        IPublishEndpoint publisher,
        HybridCache cache,
        TimeProvider clock,
        CancellationToken ct)
    {
        var order = await db.Orders.SingleOrDefaultAsync(o => o.Id == id, ct);
        if (order is null || (!IsOperations(user) && !order.IsOwnedBy(UserId(user))))
        {
            return TypedResults.NotFound();
        }
        if (!IsOperations(user) && order.Status != ShipmentStatus.Pending)
        {
            return TypedResults.Problem("Only pending orders can be cancelled online. Contact support.", statusCode: 422);
        }

        try
        {
            await publisher.Publish(order.ChangeStatus(ShipmentStatus.Cancelled, "Cancelled by " + (user.FindFirstValue("name") ?? "user"), clock.GetUtcNow()), ct);
            await db.SaveChangesAsync(ct);
        }
        catch (DomainException ex)
        {
            return TypedResults.Problem(ex.Message, statusCode: 422);
        }

        await cache.RemoveByTagAsync(CacheTag, ct);
        return TypedResults.Ok(OrderDetails.From(order));
    }
}
