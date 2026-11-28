using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ShipTrack.Contracts;
using ShipTrack.Identity.Api.Data;
using ShipTrack.Identity.Api.Services;

namespace ShipTrack.Identity.Api.Endpoints;

public sealed record RegisterRequest(
    [property: Required, EmailAddress] string Email,
    [property: Required, MinLength(8)] string Password,
    [property: Required, MaxLength(100)] string DisplayName);

public sealed record LoginRequest([property: Required] string Email, [property: Required] string Password);

public sealed record RefreshRequest([property: Required] string RefreshToken);

public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt, string RefreshToken, UserProfile User);

public sealed record UserProfile(string Id, string Email, string DisplayName, IReadOnlyList<string> Roles);

public sealed class FrontendOptions
{
    /// <summary>Origins allowed as post-OAuth redirect targets (prevents open redirects).</summary>
    public string[] AllowedRedirectOrigins { get; set; } = [];
}

public static class AuthEndpoints
{
    public const string ExternalCookie = "External";
    public const string AuthRateLimit = "auth";

    public static RouteGroupBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapPost("/register", RegisterAsync).RequireRateLimiting(AuthRateLimit).AllowAnonymous();
        group.MapPost("/login", LoginAsync).RequireRateLimiting(AuthRateLimit).AllowAnonymous();
        group.MapPost("/refresh", RefreshAsync).RequireRateLimiting(AuthRateLimit).AllowAnonymous();
        group.MapPost("/logout", LogoutAsync).RequireAuthorization();
        group.MapGet("/me", MeAsync).RequireAuthorization();
        group.MapGet("/providers", (IAuthenticationSchemeProvider schemes) => GetProvidersAsync(schemes)).AllowAnonymous();
        group.MapGet("/external/github", ChallengeGitHub).AllowAnonymous();
        group.MapGet("/external/github/complete", CompleteGitHubAsync).AllowAnonymous();

        return group;
    }

    private static async Task<Results<Ok<TokenResponse>, ValidationProblem>> RegisterAsync(
        RegisterRequest request, UserManager<AppUser> users, AuthService auth, CancellationToken ct)
    {
        var user = new AppUser { UserName = request.Email, Email = request.Email, DisplayName = request.DisplayName };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            return TypedResults.ValidationProblem(result.Errors.ToDictionary(e => e.Code, e => new[] { e.Description }));
        }

        await users.AddToRoleAsync(user, Roles.Customer);
        return TypedResults.Ok(await ToResponseAsync(user, await auth.IssueAsync(user, ct), users));
    }

    private static async Task<Results<Ok<TokenResponse>, UnauthorizedHttpResult, ProblemHttpResult>> LoginAsync(
        LoginRequest request, UserManager<AppUser> users, SignInManager<AppUser> signIn, AuthService auth, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        var check = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (check.IsLockedOut)
        {
            return TypedResults.Problem("Account locked after repeated failures. Try again later.", statusCode: StatusCodes.Status423Locked);
        }
        if (!check.Succeeded)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Ok(await ToResponseAsync(user, await auth.IssueAsync(user, ct), users));
    }

    private static async Task<Results<Ok<TokenResponse>, UnauthorizedHttpResult>> RefreshAsync(
        RefreshRequest request, AuthService auth, UserManager<AppUser> users, TokenService tokens, CancellationToken ct)
    {
        var pair = await auth.RefreshAsync(request.RefreshToken, ct);
        if (pair is null)
        {
            return TypedResults.Unauthorized();
        }

        // The new access token carries the subject; resolve the user for the profile payload.
        var sub = new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(pair.AccessToken).Subject;
        var user = await users.FindByIdAsync(sub);
        return user is null ? TypedResults.Unauthorized() : TypedResults.Ok(await ToResponseAsync(user, pair, users));
    }

    private static async Task<NoContent> LogoutAsync(RefreshRequest request, AuthService auth, CancellationToken ct)
    {
        await auth.RevokeAsync(request.RefreshToken, ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<UserProfile>, NotFound>> MeAsync(ClaimsPrincipal principal, UserManager<AppUser> users)
    {
        var user = await users.FindByIdAsync(principal.FindFirstValue("sub") ?? string.Empty);
        return user is null ? TypedResults.NotFound() : TypedResults.Ok(await ToProfileAsync(user, users));
    }

    private static async Task<Ok<string[]>> GetProvidersAsync(IAuthenticationSchemeProvider schemes)
    {
        var all = await schemes.GetAllSchemesAsync();
        return TypedResults.Ok(all.Any(s => s.Name == "GitHub") ? new[] { "github" } : []);
    }

    /// <summary>Step 1: redirect the browser to GitHub's consent page.</summary>
    private static async Task<IResult> ChallengeGitHub(
        string returnUrl, IAuthenticationSchemeProvider schemes, IOptions<FrontendOptions> frontend)
    {
        if (await schemes.GetSchemeAsync("GitHub") is null)
        {
            return TypedResults.Problem("GitHub OAuth is not configured. Set GitHub__ClientId and GitHub__ClientSecret.", statusCode: 501);
        }
        if (!IsAllowedRedirect(returnUrl, frontend.Value))
        {
            return TypedResults.BadRequest("returnUrl is not an allowed origin.");
        }

        var props = new AuthenticationProperties
        {
            RedirectUri = $"/api/auth/external/github/complete?returnUrl={Uri.EscapeDataString(returnUrl)}",
        };
        return TypedResults.Challenge(props, ["GitHub"]);
    }

    /// <summary>Step 2: GitHub has signed the user into the temporary external cookie; swap it for ShipTrack tokens.</summary>
    private static async Task<IResult> CompleteGitHubAsync(
        string returnUrl, HttpContext http, UserManager<AppUser> users, AuthService auth,
        IOptions<FrontendOptions> frontend, CancellationToken ct)
    {
        if (!IsAllowedRedirect(returnUrl, frontend.Value))
        {
            return TypedResults.BadRequest("returnUrl is not an allowed origin.");
        }

        var external = await http.AuthenticateAsync(ExternalCookie);
        var email = external.Principal?.FindFirstValue(ClaimTypes.Email);
        var providerKey = external.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!external.Succeeded || string.IsNullOrEmpty(email) || string.IsNullOrEmpty(providerKey))
        {
            return TypedResults.Redirect($"{returnUrl}#error=github_email_unavailable");
        }

        var user = await users.FindByLoginAsync("GitHub", providerKey) ?? await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new AppUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                DisplayName = external.Principal!.FindFirstValue(ClaimTypes.Name) ?? email,
            };
            await users.CreateAsync(user);
            await users.AddToRoleAsync(user, Roles.Customer);
        }
        if (await users.FindByLoginAsync("GitHub", providerKey) is null)
        {
            await users.AddLoginAsync(user, new UserLoginInfo("GitHub", providerKey, "GitHub"));
        }

        await http.SignOutAsync(ExternalCookie);
        var pair = await auth.IssueAsync(user, ct);

        // Tokens travel in the URL fragment, which browsers never send to servers or put in Referer headers.
        var fragment = $"access_token={Uri.EscapeDataString(pair.AccessToken)}&refresh_token={Uri.EscapeDataString(pair.RefreshToken)}";
        return TypedResults.Redirect($"{returnUrl}#{fragment}");
    }

    internal static bool IsAllowedRedirect(string? returnUrl, FrontendOptions options) =>
        Uri.TryCreate(returnUrl, UriKind.Absolute, out var uri)
        && options.AllowedRedirectOrigins.Any(o =>
            string.Equals(o.TrimEnd('/'), uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase));

    private static async Task<TokenResponse> ToResponseAsync(AppUser user, TokenPair pair, UserManager<AppUser> users) =>
        new(pair.AccessToken, pair.AccessTokenExpiresAt, pair.RefreshToken, await ToProfileAsync(user, users));

    private static async Task<UserProfile> ToProfileAsync(AppUser user, UserManager<AppUser> users) =>
        new(user.Id, user.Email ?? string.Empty, user.DisplayName, [.. await users.GetRolesAsync(user)]);
}
