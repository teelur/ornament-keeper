using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Accounts;

public static class AuthEndpoints
{
    private record SignInRequest(string? Username, string? Password);

    private record LinkRequest(string? Token);

    private record SetPasswordRequest(string? Token, string? Password);

    private record LinkResponse(string Username);

    private record CurrentUser(string Username, bool IsAdmin, bool HasTwoFactor);

    /// <summary>The password was right, and a code is needed to finish signing in.</summary>
    private record CodeNeeded(bool NeedsCode = true);

    public static void MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth");

        auth.MapPost("/sign-in", SignInAsync).AllowAnonymous().RequireRateLimiting(SignInLimit.Policy);
        // A POST, so the secret in the link stays out of addresses and logs.
        auth.MapPost("/password-link", CheckLinkAsync).AllowAnonymous().RequireRateLimiting(SignInLimit.Policy);
        auth.MapPost("/set-password", SetPasswordAsync).AllowAnonymous().RequireRateLimiting(SignInLimit.Policy);

        auth.MapPost(
            "/sign-out",
            async (SignInManager<AppUser> signInManager) =>
            {
                await signInManager.SignOutAsync();
                return Results.NoContent();
            }
        );

        auth.MapGet(
            "/me",
            async (ClaimsPrincipal principal, UserManager<AppUser> userManager) =>
                await userManager.GetUserAsync(principal) is { } user
                    ? Results.Ok(new CurrentUser(user.UserName!, user.IsAdmin, user.TwoFactorEnabled))
                    : Results.Unauthorized()
        );

        auth.MapTwoFactorEndpoints();
    }

    private static async Task<IResult> SignInAsync(
        SignInRequest request,
        SignInManager<AppUser> signInManager,
        IPasswordHasher<AppUser> passwordHasher
    )
    {
        // Every failure looks the same, so the answer never reveals which usernames exist.
        var failure = Results.Problem(
            "The username or password is wrong, or there were too many tries. "
                + "After too many tries, wait 15 minutes.",
            statusCode: StatusCodes.Status401Unauthorized
        );

        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrEmpty(request.Password))
        {
            return failure;
        }

        var user = await signInManager.UserManager.FindByNameAsync(request.Username.Trim());
        if (user?.PasswordHash is null)
        {
            // Take about as long as checking a real password would.
            passwordHasher.HashPassword(new AppUser(), request.Password);
            return failure;
        }

        var result = await signInManager.PasswordSignInAsync(
            user,
            request.Password,
            isPersistent: true,
            lockoutOnFailure: true
        );
        if (result.RequiresTwoFactor)
        {
            return Results.Ok(new CodeNeeded());
        }
        return result.Succeeded ? Results.NoContent() : failure;
    }

    /// <summary>Says whose link it is, without using it up.</summary>
    private static async Task<IResult> CheckLinkAsync(LinkRequest request, PasswordLinks links) =>
        await links.FindUserAsync(request.Token) is { } user
            ? Results.Ok(new LinkResponse(user.UserName!))
            : DeadLink();

    /// <summary>
    /// Sets a password through a link, and signs in. A link is no substitute for the second step, so
    /// with two-step sign-in on, a code is still needed.
    /// </summary>
    private static async Task<IResult> SetPasswordAsync(
        SetPasswordRequest request,
        PasswordLinks links,
        AccountService accounts,
        SignInManager<AppUser> signInManager
    )
    {
        if (await links.FindUserAsync(request.Token) is not { } user)
        {
            return DeadLink();
        }
        var result = await accounts.ResetPasswordAsync(user, request.Password ?? "");
        if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.ConcurrencyFailure)))
        {
            return DeadLink(); // Used or replaced a moment ago.
        }
        if (!result.Succeeded)
        {
            return result.ToProblem();
        }
        if (user.TwoFactorEnabled)
        {
            // Whoever was signed in here before must not stay signed in.
            await signInManager.Context.SignOutAsync(IdentityConstants.ApplicationScheme);
            await signInManager.PasswordSignInAsync(
                user,
                request.Password!,
                isPersistent: true,
                lockoutOnFailure: true
            );
            return Results.Ok(new CodeNeeded());
        }
        await signInManager.SignInAsync(user, isPersistent: true);
        return Results.NoContent();
    }

    private static IResult DeadLink() =>
        Results.Problem(
            "This link has expired, was already used, or was replaced by a newer one. "
                + "Ask for a new link.",
            statusCode: StatusCodes.Status410Gone
        );
}
