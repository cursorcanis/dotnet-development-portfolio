using System.Globalization;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Caching.Memory;
using ShipTrack.Tracking.Api.Domain;

namespace ShipTrack.Tracking.Api.Integrations;

public interface IWeatherClient
{
    Task<WeatherSnapshot?> GetCurrentAsync(GeoPoint point, CancellationToken ct);
}

/// <summary>Open-Meteo current conditions (free, no API key). Responses are cached for 15 minutes per ~1 km grid cell.</summary>
public sealed class OpenMeteoWeatherClient(HttpClient http, IMemoryCache cache, TimeProvider clock, ILogger<OpenMeteoWeatherClient> logger)
    : IWeatherClient
{
    public async Task<WeatherSnapshot?> GetCurrentAsync(GeoPoint point, CancellationToken ct)
    {
        var lat = Math.Round(point.Latitude, 2).ToString(CultureInfo.InvariantCulture);
        var lon = Math.Round(point.Longitude, 2).ToString(CultureInfo.InvariantCulture);
        var key = $"weather:{lat}:{lon}";

        if (cache.TryGetValue(key, out WeatherSnapshot? cached))
        {
            return cached;
        }

        try
        {
            var response = await http.GetFromJsonAsync<OpenMeteoResponse>(
                $"v1/forecast?latitude={lat}&longitude={lon}&current=temperature_2m,precipitation,weather_code,wind_speed_10m",
                ct);
            if (response?.Current is not { } c)
            {
                return null;
            }

            var snapshot = WeatherRisk.ToSnapshot(c.Temperature, c.WindSpeed, c.Precipitation, c.WeatherCode, clock.GetUtcNow());
            cache.Set(key, snapshot, TimeSpan.FromMinutes(15));
            return snapshot;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Weather lookup failed for {Lat},{Lon}", lat, lon);
            return null;
        }
    }

    private sealed record OpenMeteoResponse([property: JsonPropertyName("current")] OpenMeteoCurrent? Current);

    private sealed record OpenMeteoCurrent(
        [property: JsonPropertyName("temperature_2m")] double Temperature,
        [property: JsonPropertyName("precipitation")] double Precipitation,
        [property: JsonPropertyName("weather_code")] int WeatherCode,
        [property: JsonPropertyName("wind_speed_10m")] double WindSpeed);
}

/// <summary>Pure function that turns raw conditions into a delivery delay risk. Unit tested.</summary>
public static class WeatherRisk
{
    public static WeatherSnapshot ToSnapshot(double tempC, double windKph, double precipMm, int code, DateTimeOffset at)
    {
        var risk = Assess(windKph, precipMm, code);
        return new WeatherSnapshot(tempC, windKph, precipMm, code, Describe(code), risk, at);
    }

    public static DelayRisk Assess(double windKph, double precipMm, int code)
    {
        // WMO codes: 65/67 heavy rain, 75/77 heavy snow, 82 violent showers, 86 heavy snow showers, 95-99 thunderstorm.
        var severe = code is 65 or 67 or 75 or 77 or 82 or 86 or >= 95;
        if (severe || windKph >= 50 || precipMm >= 7.5)
        {
            return DelayRisk.High;
        }
        if (code is >= 51 and <= 86 || windKph >= 30 || precipMm >= 1)
        {
            return DelayRisk.Medium;
        }
        return DelayRisk.Low;
    }

    public static string Describe(int code) => code switch
    {
        0 => "Clear sky",
        1 or 2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        >= 51 and <= 57 => "Drizzle",
        >= 61 and <= 67 => "Rain",
        >= 71 and <= 77 => "Snow",
        >= 80 and <= 82 => "Rain showers",
        85 or 86 => "Snow showers",
        >= 95 => "Thunderstorm",
        _ => "Unknown",
    };
}
