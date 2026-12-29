using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Accounts;

public static class AdminOnly
{
    /// <summary>Asks the database every time, so a removed admin loses access right away.</summary>
    public static async ValueTask<object?> RequireAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        var id = Guid.Parse(context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return await db.Users.AnyAsync(user => user.Id == id && user.IsAdmin)
            ? await next(context)
            : Results.Problem("Only admins can do this.", statusCode: 403);
    }
}
