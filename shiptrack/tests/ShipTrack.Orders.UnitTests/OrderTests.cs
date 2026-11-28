using ShipTrack.Contracts;
using ShipTrack.Orders.Api.Domain;

namespace ShipTrack.Orders.UnitTests;

public class OrderTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static Order NewOrder(ServiceLevel level = ServiceLevel.Standard, params OrderItem[] items) =>
        Order.Create(
            "ST261128ABCDEFGH",
            "user-1",
            "casey@example.com",
            "Casey",
            new Address("1 Main St", "Atlanta", "30303", "USA"),
            new Address("2 Side St", "Chicago", "60601", "USA"),
            level,
            items.Length > 0 ? items : [new OrderItem("Books", 2, 1.5m)],
            Now);

    [Fact]
    public void Create_starts_pending_with_history_and_price()
    {
        var order = NewOrder();

        Assert.Equal(ShipmentStatus.Pending, order.Status);
        Assert.Single(order.History);
        Assert.Equal(3.0m, order.TotalWeightKg);
        Assert.Equal(PricingCalculator.Calculate(ServiceLevel.Standard, 3.0m), order.Price);
    }

    [Fact]
    public void Create_without_items_is_rejected()
    {
        Assert.Throws<DomainException>(() => Order.Create(
            "ST261128ABCDEFGH", "u", "e@x", "n",
            new Address("a", "b", "c", "d"), new Address("a", "b", "c", "d"),
            ServiceLevel.Standard, [], Now));
    }

    [Theory]
    [InlineData(ShipmentStatus.Pending, ShipmentStatus.PickedUp, true)]
    [InlineData(ShipmentStatus.Pending, ShipmentStatus.Cancelled, true)]
    [InlineData(ShipmentStatus.Pending, ShipmentStatus.Delivered, false)]
    [InlineData(ShipmentStatus.InTransit, ShipmentStatus.Cancelled, false)]
    [InlineData(ShipmentStatus.OutForDelivery, ShipmentStatus.InTransit, true)]
    [InlineData(ShipmentStatus.Delivered, ShipmentStatus.InTransit, false)]
    [InlineData(ShipmentStatus.Cancelled, ShipmentStatus.Pending, false)]
    public void CanTransition_follows_the_lifecycle(ShipmentStatus from, ShipmentStatus to, bool expected) =>
        Assert.Equal(expected, Order.CanTransition(from, to));

    [Fact]
    public void ChangeStatus_records_history_and_returns_event()
    {
        var order = NewOrder();
        var later = Now.AddHours(2);

        var evt = order.ChangeStatus(ShipmentStatus.PickedUp, "Collected at dock 4", later);

        Assert.Equal(ShipmentStatus.PickedUp, order.Status);
        Assert.Equal(later, order.UpdatedAt);
        Assert.Equal(2, order.History.Count);
        Assert.Equal(ShipmentStatus.Pending, evt.PreviousStatus);
        Assert.Equal(ShipmentStatus.PickedUp, evt.NewStatus);
        Assert.Equal("Collected at dock 4", evt.Note);
        Assert.Equal(order.TrackingNumber, evt.TrackingNumber);
    }

    [Fact]
    public void ChangeStatus_rejects_illegal_transition_and_keeps_state()
    {
        var order = NewOrder();

        var ex = Assert.Throws<DomainException>(() => order.ChangeStatus(ShipmentStatus.Delivered, null, Now));

        Assert.Contains("Pending", ex.Message, StringComparison.Ordinal);
        Assert.Equal(ShipmentStatus.Pending, order.Status);
        Assert.Single(order.History);
    }

    [Fact]
    public void Full_happy_path_reaches_delivered()
    {
        var order = NewOrder();
        foreach (var s in new[] { ShipmentStatus.PickedUp, ShipmentStatus.InTransit, ShipmentStatus.OutForDelivery, ShipmentStatus.Delivered })
        {
            order.ChangeStatus(s, null, Now);
        }

        Assert.Equal(ShipmentStatus.Delivered, order.Status);
        Assert.Equal(5, order.History.Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void OrderItem_requires_positive_quantity(int quantity) =>
        Assert.Throws<DomainException>(() => new OrderItem("x", quantity, 1));

    [Fact]
    public void IsOwnedBy_is_case_sensitive_exact_match()
    {
        var order = NewOrder();
        Assert.True(order.IsOwnedBy("user-1"));
        Assert.False(order.IsOwnedBy("USER-1"));
    }
}
