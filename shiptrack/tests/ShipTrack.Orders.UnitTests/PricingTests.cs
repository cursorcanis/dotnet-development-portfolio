using ShipTrack.Orders.Api.Domain;

namespace ShipTrack.Orders.UnitTests;

public class PricingTests
{
    [Theory]
    [InlineData(ServiceLevel.Standard, 2, 7.40)]   // 5.00 + 1.20 * 2
    [InlineData(ServiceLevel.Express, 2, 16.00)]   // 12.00 + 2.00 * 2
    [InlineData(ServiceLevel.Overnight, 2, 32.00)] // 25.00 + 3.50 * 2
    public void Calculate_applies_base_fee_and_per_kg_rate(ServiceLevel level, double kg, double expected) =>
        Assert.Equal((decimal)expected, PricingCalculator.Calculate(level, (decimal)kg));

    [Fact]
    public void Calculate_bills_a_minimum_weight() =>
        Assert.Equal(
            PricingCalculator.Calculate(ServiceLevel.Standard, PricingCalculator.MinimumBillableKg),
            PricingCalculator.Calculate(ServiceLevel.Standard, 0.1m));

    [Fact]
    public void Calculate_rejects_non_positive_weight() =>
        Assert.Throws<DomainException>(() => PricingCalculator.Calculate(ServiceLevel.Standard, 0));

    [Fact]
    public void Faster_service_is_never_cheaper()
    {
        foreach (var kg in new[] { 0.5m, 1m, 10m, 250m })
        {
            Assert.True(PricingCalculator.Calculate(ServiceLevel.Express, kg) > PricingCalculator.Calculate(ServiceLevel.Standard, kg));
            Assert.True(PricingCalculator.Calculate(ServiceLevel.Overnight, kg) > PricingCalculator.Calculate(ServiceLevel.Express, kg));
        }
    }
}

public class TrackingNumberTests
{
    [Fact]
    public void Next_produces_valid_dated_numbers()
    {
        var now = new DateTimeOffset(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);

        var tn = TrackingNumberGenerator.Next(now);

        Assert.StartsWith("ST261128", tn, StringComparison.Ordinal);
        Assert.True(TrackingNumberGenerator.IsValid(tn));
    }

    [Fact]
    public void Next_is_unique_across_many_calls()
    {
        var now = DateTimeOffset.UtcNow;
        var set = Enumerable.Range(0, 10_000).Select(_ => TrackingNumberGenerator.Next(now)).ToHashSet();
        Assert.Equal(10_000, set.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("XX261128ABCDEFGH")] // wrong prefix
    [InlineData("ST26112XABCDEFGH")] // non-digit date
    [InlineData("ST261128ABCDEFG0")] // ambiguous character 0
    [InlineData("ST261128ABCDEF")]   // too short
    public void IsValid_rejects_malformed_numbers(string? value) =>
        Assert.False(TrackingNumberGenerator.IsValid(value));
}
