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
        var admin = await db
            .Users.Where(user => user.Id == id && user.IsAdmin)
            .Select(user => new { user.TwoFactorEnabled })
            .SingleOrDefaultAsync();
        return admin switch
        {
            null => Results.Problem("Only admins can do this.", statusCode: 403),
            { TwoFactorEnabled: false } => Results.Problem(
                "Turn on two-step sign-in to do this.",
                statusCode: 403
            ),
            _ => await next(context),
        };
    }
}
