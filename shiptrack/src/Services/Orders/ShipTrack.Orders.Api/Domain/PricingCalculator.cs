using System.Security.Cryptography;

namespace ShipTrack.Orders.Api.Domain;

/// <summary>Deterministic pricing: a base fee per service level plus a per-kilogram rate.</summary>
public static class PricingCalculator
{
    private static readonly Dictionary<ServiceLevel, (decimal Base, decimal PerKg)> Rates = new()
    {
        [ServiceLevel.Standard] = (5.00m, 1.20m),
        [ServiceLevel.Express] = (12.00m, 2.00m),
        [ServiceLevel.Overnight] = (25.00m, 3.50m),
    };

    public const decimal MinimumBillableKg = 0.5m;

    public static decimal Calculate(ServiceLevel level, decimal weightKg)
    {
        if (weightKg <= 0)
        {
            throw new DomainException("Weight must be positive.");
        }
        var (baseFee, perKg) = Rates[level];
        var billable = Math.Max(weightKg, MinimumBillableKg);
        return Math.Round(baseFee + (perKg * billable), 2, MidpointRounding.AwayFromZero);
    }

    public static int EstimatedTransitDays(ServiceLevel level) => level switch
    {
        ServiceLevel.Overnight => 1,
        ServiceLevel.Express => 2,
        _ => 5,
    };
}

/// <summary>Generates human-friendly tracking numbers such as <c>ST2611284K7QZP2M</c>.</summary>
public static class TrackingNumberGenerator
{
    // No 0/O/1/I to avoid confusion when read aloud or typed.
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private static readonly System.Buffers.SearchValues<char> AlphabetValues = System.Buffers.SearchValues.Create(Alphabet);

    public static string Next(DateTimeOffset now) =>
        $"ST{now:yyMMdd}{RandomNumberGenerator.GetString(Alphabet, 8)}";

    public static bool IsValid(string? value) =>
        value is { Length: 16 }
        && value.StartsWith("ST", StringComparison.Ordinal)
        && value.AsSpan(2, 6).IndexOfAnyExceptInRange('0', '9') < 0
        && value.AsSpan(8).IndexOfAnyExcept(AlphabetValues) < 0;
}
