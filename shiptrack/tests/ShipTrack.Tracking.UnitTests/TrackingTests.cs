using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ShipTrack.Contracts;
using ShipTrack.Tracking.Api.Domain;
using ShipTrack.Tracking.Api.Integrations;
using ShipTrack.Tracking.Api.Messaging;

namespace ShipTrack.Tracking.UnitTests;

public class GeoPointTests
{
    private static readonly GeoPoint Atlanta = new(33.749, -84.388);
    private static readonly GeoPoint Chicago = new(41.8781, -87.6298);

    [Fact]
    public void Haversine_distance_matches_known_value()
    {
        // Atlanta → Chicago is ~945 km great-circle.
        Assert.InRange(Atlanta.DistanceKmTo(Chicago), 930, 960);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(1)]
    public void Lerp_interpolates_between_endpoints(double t)
    {
        var p = GeoPoint.Lerp(Atlanta, Chicago, t);
        Assert.Equal(Atlanta.Latitude + ((Chicago.Latitude - Atlanta.Latitude) * t), p.Latitude, 6);
    }

    [Fact]
    public void Lerp_clamps_out_of_range_fractions() =>
        Assert.Equal(Chicago, GeoPoint.Lerp(Atlanta, Chicago, 1.7));
}

public class WeatherRiskTests
{
    [Theory]
    [InlineData(10, 0, 0, DelayRisk.Low)]      // clear, calm
    [InlineData(35, 0, 3, DelayRisk.Medium)]   // windy
    [InlineData(10, 2, 61, DelayRisk.Medium)]  // light rain
    [InlineData(10, 0, 95, DelayRisk.High)]    // thunderstorm
    [InlineData(55, 0, 0, DelayRisk.High)]     // gale
    [InlineData(5, 9, 63, DelayRisk.High)]     // heavy precipitation
    [InlineData(5, 0, 75, DelayRisk.High)]     // heavy snow
    public void Assess_maps_conditions_to_risk(double wind, double precip, int code, DelayRisk expected) =>
        Assert.Equal(expected, WeatherRisk.Assess(wind, precip, code));

    [Theory]
    [InlineData(0, "Clear sky")]
    [InlineData(3, "Overcast")]
    [InlineData(63, "Rain")]
    [InlineData(73, "Snow")]
    [InlineData(96, "Thunderstorm")]
    public void Describe_uses_wmo_codes(int code, string expected) =>
        Assert.Equal(expected, WeatherRisk.Describe(code));
}

public class OpenMeteoClientTests
{
    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
        }
    }

    private static OpenMeteoWeatherClient Client(StubHandler handler) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://api.open-meteo.test/") },
            new MemoryCache(new MemoryCacheOptions()),
            new FakeTimeProvider(),
            NullLogger<OpenMeteoWeatherClient>.Instance);

    [Fact]
    public async Task Parses_response_and_caches_per_location()
    {
        var handler = new StubHandler(HttpStatusCode.OK,
            """{"current":{"temperature_2m":21.4,"precipitation":0.0,"weather_code":1,"wind_speed_10m":12.0}}""");
        var client = Client(handler);

        var first = await client.GetCurrentAsync(new GeoPoint(33.749, -84.388), CancellationToken.None);
        var second = await client.GetCurrentAsync(new GeoPoint(33.7491, -84.3881), CancellationToken.None);

        Assert.NotNull(first);
        Assert.Equal(21.4, first.TemperatureC);
        Assert.Equal(DelayRisk.Low, first.DelayRisk);
        Assert.Same(first, second);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Upstream_failure_returns_null_instead_of_throwing()
    {
        var client = Client(new StubHandler(HttpStatusCode.ServiceUnavailable, "{}"));
        Assert.Null(await client.GetCurrentAsync(new GeoPoint(0, 0), CancellationToken.None));
    }
}

public class OfflineGeocoderTests
{
    [Fact]
    public async Task Known_city_resolves_to_its_coordinates()
    {
        var p = await new OfflineGeocodingClient().GeocodeAsync("55 Trinity Ave SW, Atlanta 30303, USA", CancellationToken.None);
        Assert.Equal(new GeoPoint(33.749, -84.388), p);
    }

    [Fact]
    public async Task Unknown_address_is_deterministic()
    {
        var geo = new OfflineGeocodingClient();
        var a = await geo.GeocodeAsync("1 Nowhere Rd, Smallville", CancellationToken.None);
        var b = await geo.GeocodeAsync("1 Nowhere Rd, Smallville", CancellationToken.None);
        Assert.Equal(a, b);
    }
}

public class TimelineTextTests
{
    [Fact]
    public void Describe_appends_dispatcher_note() =>
        Assert.Equal("Delivered — Left with reception", OrderStatusChangedConsumer.Describe(ShipmentStatus.Delivered, "Left with reception"));
}
