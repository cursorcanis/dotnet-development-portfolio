using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Testcontainers.MsSql;

namespace ShipTrack.Orders.IntegrationTests;

/// <summary>Boots the real Orders API against a disposable SQL Server container.</summary>
public sealed class OrdersApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SigningKey = "integration-test-signing-key-0123456789abcdef";
    private const string Issuer = "shiptrack-identity";
    private const string Audience = "shiptrack-api";

    private readonly MsSqlContainer _sql = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public async ValueTask InitializeAsync() => await _sql.StartAsync();

    public new async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await _sql.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // UseSetting is applied before Program.cs reads configuration (minimal hosting model).
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:OrdersDb", _sql.GetConnectionString().Replace("Database=master", "Database=ShipTrackOrdersTests", StringComparison.Ordinal));
        builder.UseSetting("ConnectionStrings:Redis", string.Empty);
        builder.UseSetting("Messaging:Transport", "InMemory");
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("Jwt:Issuer", Issuer);
        builder.UseSetting("Jwt:Audience", Audience);
    }

    /// <summary>An HttpClient authenticated as the given user/roles via a locally minted JWT.</summary>
    public HttpClient ClientFor(string userId, params string[] roles)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(userId, roles));
        return client;
    }

    private static string Token(string userId, string[] roles)
    {
        var claims = new List<Claim>
        {
            new("sub", userId),
            new("email", $"{userId}@example.com"),
            new("name", userId),
        };
        claims.AddRange(roles.Select(r => new Claim("role", r)));

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            Subject = new ClaimsIdentity(claims),
            Expires = DateTime.UtcNow.AddMinutes(10),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256),
        });
    }
}
