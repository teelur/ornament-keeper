using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Accounts;

public static class AuthEndpoints
{
    private record SignInRequest(string? Email, string? Password);

    private record CurrentUser(string Email, bool IsAdmin);

    public static void MapAuthEndpoints(this IEndpointRouteBuilder api)
    {
        var auth = api.MapGroup("/auth");

        auth.MapPost("/sign-in", SignInAsync).AllowAnonymous();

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
                    ? Results.Ok(new CurrentUser(user.Email!, user.IsAdmin))
                    : Results.Unauthorized()
        );
    }

    private static async Task<IResult> SignInAsync(
        SignInRequest request,
        SignInManager<AppUser> signInManager,
        IPasswordHasher<AppUser> passwordHasher
    )
    {
        // Every failure looks the same, so the answer never reveals which emails have accounts.
        var failure = Results.Problem(
            "The email or password is wrong, or there were too many tries. "
                + "After too many tries, wait 15 minutes.",
            statusCode: StatusCodes.Status401Unauthorized
        );

        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return failure;
        }

        var user = await signInManager.UserManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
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
        return result.Succeeded ? Results.NoContent() : failure;
    }
}
