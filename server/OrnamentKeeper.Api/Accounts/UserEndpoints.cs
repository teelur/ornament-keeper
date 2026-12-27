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

    private record UserResponse(Guid Id, string Username, bool IsAdmin, bool HasPassword, int OrnamentCount);

    public static void MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/users").AddEndpointFilter(RequireAdminAsync);
        users.MapGet("/", ListAsync);
        users.MapPost("/", AddAsync);
        users.MapPost("/{id:guid}/password-link", CreateLinkAsync);
        users.MapDelete("/{id:guid}", DeleteAsync);
    }

    /// <summary>Asks the database every time, so a removed admin loses access right away.</summary>
    private static async ValueTask<object?> RequireAdminAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var id = GetId(context.HttpContext.User);
        return await db.Users.AnyAsync(user => user.Id == id && user.IsAdmin)
            ? await next(context)
            : Results.Problem("Only admins can manage users.", statusCode: 403);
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
