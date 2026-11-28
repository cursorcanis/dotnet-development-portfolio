using System.Globalization;
using System.Text.Json.Serialization;
using ShipTrack.Tracking.Api.Domain;

namespace ShipTrack.Tracking.Api.Integrations;

public interface IGeocodingClient
{
    Task<GeoPoint?> GeocodeAsync(string address, CancellationToken ct);
}

/// <summary>
/// OpenStreetMap Nominatim (free, no key). Usage policy: identify the app via User-Agent and stay under 1 req/s.
/// https://operations.osmfoundation.org/policies/nominatim/
/// </summary>
public sealed class NominatimGeocodingClient(HttpClient http, ILogger<NominatimGeocodingClient> logger) : IGeocodingClient
{
    private static readonly SemaphoreSlim Throttle = new(1, 1);

    public async Task<GeoPoint?> GeocodeAsync(string address, CancellationToken ct)
    {
        await Throttle.WaitAsync(ct);
        try
        {
            var results = await http.GetFromJsonAsync<NominatimResult[]>(
                $"search?format=jsonv2&limit=1&q={Uri.EscapeDataString(address)}", ct);
            var first = results?.FirstOrDefault();
            if (first is null)
            {
                // Retry with just the city/country part, which is usually enough for a map pin.
                var coarse = string.Join(',', address.Split(',').Skip(1));
                if (!string.IsNullOrWhiteSpace(coarse))
                {
                    await Task.Delay(1000, ct);
                    results = await http.GetFromJsonAsync<NominatimResult[]>(
                        $"search?format=jsonv2&limit=1&q={Uri.EscapeDataString(coarse)}", ct);
                    first = results?.FirstOrDefault();
                }
            }
            return first is null
                ? null
                : new GeoPoint(double.Parse(first.Lat, CultureInfo.InvariantCulture), double.Parse(first.Lon, CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or FormatException)
        {
            logger.LogWarning(ex, "Geocoding failed for {Address}", address);
            return null;
        }
        finally
        {
            // Respect the 1 request/second policy.
            _ = Task.Delay(1000, CancellationToken.None).ContinueWith(_ => Throttle.Release(), TaskScheduler.Default);
        }
    }

    private sealed record NominatimResult([property: JsonPropertyName("lat")] string Lat, [property: JsonPropertyName("lon")] string Lon);
}

/// <summary>Offline fallback: a small city table plus a deterministic hash, so the demo works without internet.</summary>
public sealed class OfflineGeocodingClient : IGeocodingClient
{
    private static readonly Dictionary<string, GeoPoint> Cities = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Atlanta"] = new(33.749, -84.388),
        ["New York"] = new(40.7128, -74.006),
        ["Chicago"] = new(41.8781, -87.6298),
        ["Los Angeles"] = new(34.0522, -118.2437),
        ["Seattle"] = new(47.6062, -122.3321),
        ["Miami"] = new(25.7617, -80.1918),
        ["Dallas"] = new(32.7767, -96.797),
        ["Denver"] = new(39.7392, -104.9903),
        ["Boston"] = new(42.3601, -71.0589),
        ["Charlotte"] = new(35.2271, -80.8431),
        ["Nashville"] = new(36.1627, -86.7816),
        ["Orlando"] = new(28.5384, -81.3789),
        ["Austin"] = new(30.2672, -97.7431),
        ["Phoenix"] = new(33.4484, -112.074),
        ["San Francisco"] = new(37.7749, -122.4194),
        ["Toronto"] = new(43.6532, -79.3832),
        ["London"] = new(51.5072, -0.1276),
        ["Madrid"] = new(40.4168, -3.7038),
        ["Mexico City"] = new(19.4326, -99.1332),
    };

    public Task<GeoPoint?> GeocodeAsync(string address, CancellationToken ct)
    {
        foreach (var (city, point) in Cities)
        {
            if (address.Contains(city, StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult<GeoPoint?>(point);
            }
        }

        // Stable pseudo-location inside the continental US.
        var hash = (uint)StringComparer.OrdinalIgnoreCase.GetHashCode(address);
        var lat = 30 + (hash % 1500 / 100.0);
        var lon = -120 + (hash / 1500 % 4500 / 100.0);
        return Task.FromResult<GeoPoint?>(new GeoPoint(lat, lon));
    }
}
