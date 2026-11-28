using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShipTrack.Identity.Api.Data;

namespace ShipTrack.Identity.Api.Services;

/// <summary>Issues, rotates and revokes token pairs.</summary>
public sealed class AuthService(
    AppIdentityDbContext db,
    UserManager<AppUser> users,
    TokenService tokens,
    TimeProvider clock,
    ILogger<AuthService> logger)
{
    public async Task<TokenPair> IssueAsync(AppUser user, CancellationToken ct)
    {
        var roles = await users.GetRolesAsync(user);
        var (access, expires) = tokens.CreateAccessToken(user, roles);
        var (raw, hash, refreshExpires) = tokens.CreateRefreshToken();

        db.RefreshTokens.Add(new RefreshToken { UserId = user.Id, TokenHash = hash, ExpiresAt = refreshExpires });
        await db.SaveChangesAsync(ct);

        return new TokenPair(access, expires, raw);
    }

    /// <summary>
    /// Rotates a refresh token. Presenting an already-rotated token revokes the whole family,
    /// which limits the damage if a refresh token is stolen.
    /// </summary>
    public async Task<TokenPair?> RefreshAsync(string rawRefreshToken, CancellationToken ct)
    {
        var hash = TokenService.Hash(rawRefreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        var now = clock.GetUtcNow();

        if (stored is null)
        {
            return null;
        }

        if (!stored.IsActive(now))
        {
            if (stored.ReplacedByHash is not null)
            {
                logger.LogWarning("Refresh token reuse detected for user {UserId}; revoking all sessions", stored.UserId);
                await RevokeAllAsync(stored.UserId, ct);
            }
            return null;
        }

        var user = await users.FindByIdAsync(stored.UserId);
        if (user is null)
        {
            return null;
        }

        var pair = await IssueAsync(user, ct);
        stored.RevokedAt = now;
        stored.ReplacedByHash = TokenService.Hash(pair.RefreshToken);
        await db.SaveChangesAsync(ct);
        return pair;
    }

    public async Task RevokeAsync(string rawRefreshToken, CancellationToken ct)
    {
        var hash = TokenService.Hash(rawRefreshToken);
        await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, clock.GetUtcNow()), ct);
    }

    private Task RevokeAllAsync(string userId, CancellationToken ct) =>
        db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, clock.GetUtcNow()), ct);
}
