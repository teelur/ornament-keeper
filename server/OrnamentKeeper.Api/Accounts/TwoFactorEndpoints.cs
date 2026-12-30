using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Accounts;

/// <summary>
/// Two-step sign-in: after the password, a code from an authenticator app, or one of the recovery
/// codes that are each good once.
/// </summary>
public static class TwoFactorEndpoints
{
    private const string Issuer = "Ornament Keeper";
    private const int RecoveryCodeCount = 10;

    private record PasswordRequest(string? Password);

    private record CodeRequest(string? Code);

    private record Status(int RecoveryCodesLeft);

    private record Setup(string Secret, string Uri);

    private record RecoveryCodes(IReadOnlyList<string> Codes);

    public static void MapTwoFactorEndpoints(this IEndpointRouteBuilder auth)
    {
        auth.MapPost("/sign-in/code", SignInWithCodeAsync)
            .AllowAnonymous()
            .RequireRateLimiting(SignInLimit.Policy);

        var twoFactor = auth.MapGroup("/two-factor");
        twoFactor.MapGet("/", GetAsync);
        twoFactor.MapPost("/setup", SetUpAsync);
        twoFactor.MapPost("/enable", EnableAsync);
        twoFactor.MapPost("/recovery-codes", ReplaceRecoveryCodesAsync);
        twoFactor.MapPost("/disable", DisableAsync);
    }

    /// <summary>The second step, for someone who just entered the right password.</summary>
    private static async Task<IResult> SignInWithCodeAsync(
        CodeRequest request,
        HttpContext context,
        SignInManager<AppUser> signInManager
    )
    {
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is not { } user)
        {
            return Results.Problem(
                "That took too long. Enter your password again.",
                statusCode: StatusCodes.Status410Gone
            );
        }

        // Wrong codes count like wrong passwords, so they cannot be guessed one after another.
        var failure = Results.Problem(
            "That code did not work, or there were too many tries. "
                + "After too many tries, wait 15 minutes.",
            statusCode: StatusCodes.Status401Unauthorized
        );
        var users = signInManager.UserManager;
        if (await users.IsLockedOutAsync(user))
        {
            return failure;
        }

        var code = (request.Code ?? "").Replace(" ", "").ToUpperInvariant();
        if (code.Length == 6 && code.All(char.IsAsciiDigit))
        {
            var result = await signInManager.TwoFactorAuthenticatorSignInAsync(
                code,
                isPersistent: true,
                rememberClient: false
            );
            return result.Succeeded ? Results.NoContent() : failure;
        }

        // Done by hand, since SignInManager neither counts wrong recovery codes nor stays signed in.
        if (!(await users.RedeemTwoFactorRecoveryCodeAsync(user, code)).Succeeded)
        {
            await users.AccessFailedAsync(user);
            return failure;
        }
        await users.ResetAccessFailedCountAsync(user);
        await context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        await signInManager.SignInAsync(user, isPersistent: true);
        return Results.NoContent();
    }

    private static async Task<IResult> GetAsync(
        ClaimsPrincipal principal,
        UserManager<AppUser> users
    ) =>
        await users.GetUserAsync(principal) is { } user
            ? Results.Ok(new Status(await users.CountRecoveryCodesAsync(user)))
            : Results.Unauthorized();

    /// <summary>Makes a new secret for an authenticator app. Nothing changes until it is used.</summary>
    private static async Task<IResult> SetUpAsync(
        PasswordRequest request,
        ClaimsPrincipal principal,
        SignInManager<AppUser> signInManager
    )
    {
        var users = signInManager.UserManager;
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return Results.Unauthorized();
        }
        if (await CheckPasswordAsync(signInManager, user, request.Password) is { } problem)
        {
            return problem;
        }
        if (user.TwoFactorEnabled)
        {
            return Results.Problem("Two-step sign-in is already on.", statusCode: 409);
        }

        await users.ResetAuthenticatorKeyAsync(user);
        await signInManager.RefreshSignInAsync(user);
        var secret = (await users.GetAuthenticatorKeyAsync(user))!;
        var issuer = Uri.EscapeDataString(Issuer);
        var account = Uri.EscapeDataString(user.UserName!);
        return Results.Ok(
            new Setup(secret, $"otpauth://totp/{issuer}:{account}?secret={secret}&issuer={issuer}")
        );
    }

    /// <summary>Turns it on once a code shows that the authenticator app has the secret.</summary>
    private static async Task<IResult> EnableAsync(
        CodeRequest request,
        ClaimsPrincipal principal,
        SignInManager<AppUser> signInManager
    )
    {
        var users = signInManager.UserManager;
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return Results.Unauthorized();
        }
        if (user.TwoFactorEnabled)
        {
            return Results.Problem("Two-step sign-in is already on.", statusCode: 409);
        }

        var code = (request.Code ?? "").Replace(" ", "");
        var isRight = await users.VerifyTwoFactorTokenAsync(
            user,
            users.Options.Tokens.AuthenticatorTokenProvider,
            code
        );
        if (!isRight)
        {
            return AccountProblems.ForField(
                "code",
                "That code did not work. Enter the one showing now."
            );
        }

        await users.SetTwoFactorEnabledAsync(user, true);
        var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        // Ends the sessions on other devices, and keeps this one.
        await signInManager.RefreshSignInAsync(user);
        return Results.Ok(new RecoveryCodes([.. codes!]));
    }

    private static async Task<IResult> ReplaceRecoveryCodesAsync(
        PasswordRequest request,
        ClaimsPrincipal principal,
        SignInManager<AppUser> signInManager
    )
    {
        var users = signInManager.UserManager;
        if (await users.GetUserAsync(principal) is not { } user)
        {
            return Results.Unauthorized();
        }
        if (await CheckPasswordAsync(signInManager, user, request.Password) is { } problem)
        {
            return problem;
        }
        if (!user.TwoFactorEnabled)
        {
            return Results.Problem("Two-step sign-in is off.", statusCode: 409);
        }

        var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodeCount);
        await signInManager.RefreshSignInAsync(user);
        return Results.Ok(new RecoveryCodes([.. codes!]));
    }

    private static async Task<IResult> DisableAsync(
        PasswordRequest request,
        ClaimsPrincipal principal,
        SignInManager<AppUser> signInManager,
        AccountService accounts
    )
    {
        if (await signInManager.UserManager.GetUserAsync(principal) is not { } user)
        {
            return Results.Unauthorized();
        }
        if (await CheckPasswordAsync(signInManager, user, request.Password) is { } problem)
        {
            return problem;
        }

        await accounts.TurnOffTwoFactorAsync(user);
        await signInManager.RefreshSignInAsync(user);
        return Results.NoContent();
    }

    /// <summary>
    /// Asked before changing how someone signs in, so a phone left unlocked is not enough. A wrong
    /// one counts toward the lockout.
    /// </summary>
    private static async Task<IResult?> CheckPasswordAsync(
        SignInManager<AppUser> signInManager,
        AppUser user,
        string? password
    )
    {
        var result = await signInManager.CheckPasswordSignInAsync(
            user,
            password ?? "",
            lockoutOnFailure: true
        );
        if (!result.Succeeded)
        {
            return AccountProblems.ForField(
                "password",
                result.IsLockedOut
                    ? "Too many tries. Wait 15 minutes."
                    : "That password is wrong."
            );
        }
        await signInManager.UserManager.ResetAccessFailedCountAsync(user);
        return null;
    }
}
