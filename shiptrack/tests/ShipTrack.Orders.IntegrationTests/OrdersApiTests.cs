using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ShipTrack.Contracts;
using ShipTrack.Orders.Api.Domain;
using ShipTrack.Orders.Api.Endpoints;

namespace ShipTrack.Orders.IntegrationTests;

[Trait("Category", "Integration")]
public sealed class OrdersApiTests(OrdersApiFactory factory) : IClassFixture<OrdersApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static CreateOrderRequest NewOrder(string city = "Chicago") => new(
        new AddressDto("55 Trinity Ave SW", "Atlanta", "30303", "USA"),
        new AddressDto("233 S Wacker Dr", city, "60606", "USA"),
        ServiceLevel.Express,
        [new OrderItemDto("Laptop", 1, 2.5m)]);

    private static async Task<OrderDetails> CreateAsync(HttpClient client, string city = "Chicago")
    {
        var response = await client.PostAsJsonAsync("/api/orders", NewOrder(city), Json, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderDetails>(Json, TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task Anonymous_requests_are_rejected()
    {
        var response = await factory.CreateClient().GetAsync("/api/orders", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Quote_is_public()
    {
        var response = await factory.CreateClient().PostAsJsonAsync("/api/orders/quote", new QuoteRequest(ServiceLevel.Standard, 2), Json, TestContext.Current.CancellationToken);
        var quote = await response.Content.ReadFromJsonAsync<QuoteResponse>(Json, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(7.40m, quote!.Price);
    }

    [Fact]
    public async Task Customer_can_create_and_read_own_order()
    {
        var client = factory.ClientFor("customer-a", Roles.Customer);

        var created = await CreateAsync(client);
        var fetched = await client.GetFromJsonAsync<OrderDetails>($"/api/orders/{created.Id}", Json, TestContext.Current.CancellationToken);

        Assert.Equal(ShipmentStatus.Pending, fetched!.Status);
        Assert.Equal(17.00m, fetched.Price); // Express: 12.00 + 2.00 * 2.5
        Assert.True(TrackingNumberGenerator.IsValid(fetched.TrackingNumber));
        Assert.Contains(ShipmentStatus.PickedUp, fetched.AllowedNextStatuses);
    }

    [Fact]
    public async Task Customers_cannot_see_each_others_orders()
    {
        var created = await CreateAsync(factory.ClientFor("customer-b", Roles.Customer));

        var response = await factory.ClientFor("customer-c", Roles.Customer).GetAsync($"/api/orders/{created.Id}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Invalid_payload_returns_validation_problem()
    {
        var bad = NewOrder() with { Items = [] };
        var response = await factory.ClientFor("customer-d", Roles.Customer).PostAsJsonAsync("/api/orders", bad, Json, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Only_dispatchers_can_change_status()
    {
        var created = await CreateAsync(factory.ClientFor("customer-e", Roles.Customer));
        var body = new UpdateStatusRequest(ShipmentStatus.PickedUp, "Collected");

        var asCustomer = await factory.ClientFor("customer-e", Roles.Customer).PatchAsJsonAsync($"/api/orders/{created.Id}/status", body, Json, TestContext.Current.CancellationToken);
        var asDispatcher = await factory.ClientFor("dispatcher-1", Roles.Dispatcher).PatchAsJsonAsync($"/api/orders/{created.Id}/status", body, Json, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, asCustomer.StatusCode);
        Assert.Equal(HttpStatusCode.OK, asDispatcher.StatusCode);
        var updated = await asDispatcher.Content.ReadFromJsonAsync<OrderDetails>(Json, TestContext.Current.CancellationToken);
        Assert.Equal(ShipmentStatus.PickedUp, updated!.Status);
        Assert.Equal(2, updated.History.Count);
    }

    [Fact]
    public async Task Illegal_transition_returns_422()
    {
        var created = await CreateAsync(factory.ClientFor("customer-f", Roles.Customer));
        var response = await factory.ClientFor("dispatcher-1", Roles.Dispatcher)
            .PatchAsJsonAsync($"/api/orders/{created.Id}/status", new UpdateStatusRequest(ShipmentStatus.Delivered, null), Json, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Stale_etag_returns_409_conflict()
    {
        var created = await CreateAsync(factory.ClientFor("customer-g", Roles.Customer));
        var dispatcher = factory.ClientFor("dispatcher-1", Roles.Dispatcher);

        // First update succeeds and bumps the rowversion...
        using var first = new HttpRequestMessage(HttpMethod.Patch, $"/api/orders/{created.Id}/status")
        {
            Content = JsonContent.Create(new UpdateStatusRequest(ShipmentStatus.PickedUp, null), options: Json),
        };
        first.Headers.TryAddWithoutValidation("If-Match", $"\"{created.ETag}\"");
        Assert.Equal(HttpStatusCode.OK, (await dispatcher.SendAsync(first, TestContext.Current.CancellationToken)).StatusCode);

        // ...so replaying the original ETag is a lost-update attempt.
        using var second = new HttpRequestMessage(HttpMethod.Patch, $"/api/orders/{created.Id}/status")
        {
            Content = JsonContent.Create(new UpdateStatusRequest(ShipmentStatus.InTransit, null), options: Json),
        };
        second.Headers.TryAddWithoutValidation("If-Match", $"\"{created.ETag}\"");
        Assert.Equal(HttpStatusCode.Conflict, (await dispatcher.SendAsync(second, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Search_and_paging_work_for_operations()
    {
        var customer = factory.ClientFor("customer-h", Roles.Customer);
        await CreateAsync(customer, "Reykjavik");
        await CreateAsync(customer, "Reykjavik");

        var page = await factory.ClientFor("admin-1", Roles.Admin)
            .GetFromJsonAsync<PagedResult<OrderSummary>>("/api/orders?search=Reykjavik&pageSize=1", Json, TestContext.Current.CancellationToken);

        Assert.Equal(2, page!.TotalCount);
        Assert.Single(page.Items);
        Assert.Equal(2, page.TotalPages);
    }
}
