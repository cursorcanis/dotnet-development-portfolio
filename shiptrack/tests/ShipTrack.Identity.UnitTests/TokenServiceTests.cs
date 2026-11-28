using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ShipTrack.Identity.Api.Data;
using ShipTrack.Identity.Api.Endpoints;
using ShipTrack.Identity.Api.Services;
using ShipTrack.ServiceDefaults;

namespace ShipTrack.Identity.UnitTests;

public class TokenServiceTests
{
    private static readonly JwtOptions Options = new()
    {
        Issuer = "test-issuer",
        Audience = "test-audience",
        SigningKey = "unit-test-signing-key-that-is-long-enough-123",
        AccessTokenMinutes = 15,
        RefreshTokenDays = 7,
    };

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero));
    private readonly AppUser _user = new() { Id = "user-42", Email = "dana@example.com", UserName = "dana@example.com", DisplayName = "Dana" };

    private TokenService Sut() => new(Microsoft.Extensions.Options.Options.Create(Options), _clock);

    [Fact]
    public async Task Access_token_is_signed_and_carries_identity_claims()
    {
        var (token, expires) = Sut().CreateAccessToken(_user, ["Dispatcher", "Admin"]);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = Options.Issuer,
            ValidAudience = Options.Audience,
            IssuerSigningKey = Options.CreateSigningKey(),
            // The fake clock is in the past relative to real time; validate signature/claims, not lifetime.
            ValidateLifetime = false,
        });

        Assert.True(result.IsValid, result.Exception?.Message);
        var jwt = (JsonWebToken)result.SecurityToken;
        Assert.Equal("user-42", jwt.Subject);
        Assert.Equal("dana@example.com", jwt.GetClaim("email").Value);
        Assert.Equal("Dana", jwt.GetClaim("name").Value);
        Assert.Equal(["Dispatcher", "Admin"], jwt.Claims.Where(c => c.Type == "role").Select(c => c.Value));
        Assert.Equal(_clock.GetUtcNow().AddMinutes(15), expires);
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_rejected()
    {
        var (token, _) = Sut().CreateAccessToken(_user, []);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = Options.Issuer,
            ValidAudience = Options.Audience,
            IssuerSigningKey = new SymmetricSecurityKey("a-completely-different-key-0000000000000"u8.ToArray()),
            ValidateLifetime = false,
        });

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Refresh_tokens_are_random_and_only_the_hash_is_stored()
    {
        var sut = Sut();
        var a = sut.CreateRefreshToken();
        var b = sut.CreateRefreshToken();

        Assert.NotEqual(a.Raw, b.Raw);
        Assert.NotEqual(a.Raw, a.Hash);
        Assert.Equal(TokenService.Hash(a.Raw), a.Hash);
        Assert.Equal(_clock.GetUtcNow().AddDays(7), a.ExpiresAt);
    }

    [Fact]
    public void RefreshToken_IsActive_respects_expiry_and_revocation()
    {
        var now = _clock.GetUtcNow();
        var token = new RefreshToken { UserId = "u", TokenHash = "h", ExpiresAt = now.AddMinutes(1) };

        Assert.True(token.IsActive(now));
        Assert.False(token.IsActive(now.AddMinutes(2)));
        token.RevokedAt = now;
        Assert.False(token.IsActive(now));
    }
}

public class RedirectValidationTests
{
    private static readonly FrontendOptions Frontend = new() { AllowedRedirectOrigins = ["http://localhost:3000", "https://app.shiptrack.dev/"] };

    [Theory]
    [InlineData("http://localhost:3000/auth/callback", true)]
    [InlineData("https://app.shiptrack.dev/auth/callback", true)]
    [InlineData("http://localhost:3001/auth/callback", false)]       // different port
    [InlineData("https://evil.example/auth/callback", false)]        // open redirect attempt
    [InlineData("https://app.shiptrack.dev.evil.example/x", false)]  // suffix trick
    [InlineData("/auth/callback", false)]                            // relative
    [InlineData(null, false)]
    public void Only_configured_origins_are_allowed(string? url, bool expected) =>
        Assert.Equal(expected, AuthEndpoints.IsAllowedRedirect(url, Frontend));
}
