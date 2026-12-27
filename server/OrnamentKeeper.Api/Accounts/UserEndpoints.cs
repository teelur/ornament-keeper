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
    private const int EmailMaxLength = 256;

    private record NewUser(string? Email, string? Password);

    private record NewPassword(string? Password);

    private record UserResponse(Guid Id, string Email, bool IsAdmin, int OrnamentCount);

    public static void MapUserEndpoints(this IEndpointRouteBuilder api)
    {
        var users = api.MapGroup("/users").AddEndpointFilter(RequireAdminAsync);
        users.MapGet("/", ListAsync);
        users.MapPost("/", AddAsync);
        users.MapPut("/{id:guid}/password", ResetPasswordAsync);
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
            .Users.OrderBy(user => user.NormalizedEmail)
            .Select(user => new UserResponse(
                user.Id,
                user.Email!,
                user.IsAdmin,
                db.Ornaments.Count(ornament => ornament.CollectionId == user.CollectionId)
            ))
            .ToListAsync();

    private static async Task<IResult> AddAsync(NewUser input, AccountService accounts)
    {
        var email = OrnamentInput.Clean(input.Email) ?? "";
        if (email.Length > EmailMaxLength)
        {
            return Problem("email", $"Use {EmailMaxLength} characters or fewer.");
        }
        var result = await accounts.CreateAsync(email, input.Password ?? "");
        return result.Succeeded ? Results.NoContent() : Problem(result);
    }

    private static async Task<IResult> ResetPasswordAsync(
        Guid id,
        NewPassword input,
        UserManager<AppUser> userManager,
        AccountService accounts
    )
    {
        if (await userManager.FindByIdAsync(id.ToString()) is not { } user)
        {
            return Results.NotFound();
        }
        var result = await accounts.ResetPasswordAsync(user, input.Password ?? "");
        return result.Succeeded ? Results.NoContent() : Problem(result);
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        ClaimsPrincipal currentUser,
        AccountService accounts
    )
    {
        // This also means there is always an admin left.
        if (id == GetId(currentUser))
        {
            return Results.Problem("You cannot remove your own account.", statusCode: 409);
        }
        return await accounts.DeleteAsync(id) ? Results.NoContent() : Results.NotFound();
    }

    private static IResult Problem(IdentityResult result)
    {
        var error = result.Errors.First();
        return error.Code switch
        {
            nameof(IdentityErrorDescriber.DuplicateEmail)
            or nameof(IdentityErrorDescriber.DuplicateUserName) => Problem(
                "email",
                "This email already has an account."
            ),
            nameof(IdentityErrorDescriber.InvalidEmail)
            or nameof(IdentityErrorDescriber.InvalidUserName) => Problem(
                "email",
                "Enter a valid email address."
            ),
            nameof(IdentityErrorDescriber.PasswordTooShort) => Problem(
                "password",
                "Use at least 12 characters."
            ),
            _ => Problem("password", error.Description),
        };
    }

    private static IResult Problem(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
