using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrnamentKeeper.Api.Data;
using OrnamentKeeper.Api.Ornaments;

namespace OrnamentKeeper.Api.Accounts;

/// <summary>
/// Lets admins manage accounts. It shows how many ornaments someone has, but never which ones.
/// </summary>
public static class UserEndpoints
{
    private record NewUser(string? Username);

    private record NewLink(string Token);

    private record UserResponse(Guid Id, string Username, bool IsAdmin, bool HasPassword, bool HasTwoFactor, int OrnamentCount);

    public static void MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/users").AddEndpointFilter(AdminOnly.RequireAsync);
        users.MapGet("/", ListAsync);
        users.MapPost("/", AddAsync);
        users.MapPost("/{id:guid}/password-link", CreateLinkAsync);
        users.MapDelete("/{id:guid}/two-factor", TurnOffTwoFactorAsync);
        users.MapDelete("/{id:guid}", DeleteAsync);
    }

    private static Guid GetId(ClaimsPrincipal user) =>
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static Task<List<UserResponse>> ListAsync(AppDbContext db) =>
        db
            .Users.OrderBy(user => user.NormalizedUserName)
            .Select(user => new UserResponse(
                user.Id,
                user.UserName!,
                user.IsAdmin,
                user.PasswordHash != null,
                user.TwoFactorEnabled,
                db.Ornaments.Count(ornament => ornament.CollectionId == user.CollectionId)
            ))
            .ToListAsync();

    private static async Task<IResult> AddAsync(
        NewUser input,
        AccountService accounts,
        UserManager<AppUser> userManager,
        PasswordLinks links
    )
    {
        var username = OrnamentInput.Clean(input.Username) ?? "";
        var result = await accounts.CreateAsync(username, password: null);
        if (!result.Succeeded)
        {
            return result.ToProblem();
        }
        var user = await userManager.FindByNameAsync(username);
        return await CreateLinkAsync(user!.Id, links);
    }

    /// <summary>The current password keeps working until the link is used.</summary>
    private static async Task<IResult> CreateLinkAsync(Guid id, PasswordLinks links) =>
        await links.CreateAsync(id) is { } token
            ? Results.Ok(new NewLink(token))
            : Results.NotFound();

    /// <summary>For someone who lost their authenticator app and recovery codes.</summary>
    private static async Task<IResult> TurnOffTwoFactorAsync(
        Guid id,
        ClaimsPrincipal currentUser,
        UserManager<AppUser> userManager,
        AccountService accounts
    )
    {
        if (id == GetId(currentUser))
        {
            return Results.Problem("Use the Security page for your own account.", statusCode: 409);
        }
        if (await userManager.FindByIdAsync(id.ToString()) is not { } user)
        {
            return Results.NotFound();
        }
        await accounts.TurnOffTwoFactorAsync(user);
        return Results.NoContent();
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ClaimsPrincipal currentUser,
        AccountService accounts
    )
    {
        if (id == GetId(currentUser))
        {
            return Results.Problem("You cannot remove your own account.", statusCode: 409);
        }
        return await accounts.DeleteAsync(id) switch
        {
            DeleteAccountResult.Deleted => Results.NoContent(),
            DeleteAccountResult.LastAdmin => Results.Problem(
                "The last admin cannot be removed.",
                statusCode: 409
            ),
            _ => Results.NotFound(),
        };
    }
}
