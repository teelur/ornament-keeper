using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Ornaments;

/// <summary>
/// The signed-in user's collection. Endpoints read ornaments and series only through this class,
/// so they never see another collection's.
/// </summary>
public class CurrentCollection(AppDbContext db, IHttpContextAccessor http)
{
    private Guid? _id;

    /// <summary>
    /// Refuses people whose account was just removed. Their cookie still works until the next check of
    /// the security stamp.
    /// </summary>
    public static async ValueTask<object?> RequireAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next
    )
    {
        var collection = context.HttpContext.RequestServices.GetRequiredService<CurrentCollection>();
        return await collection.FindIdAsync() is null ? Results.Unauthorized() : await next(context);
    }

    public async Task<Guid> GetIdAsync() =>
        await FindIdAsync() ?? throw new InvalidOperationException("The account no longer exists.");

    private async Task<Guid?> FindIdAsync()
    {
        var userId = Guid.Parse(http.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        return _id ??= await db
            .Users.Where(user => user.Id == userId)
            .Select(user => (Guid?)user.CollectionId)
            .SingleOrDefaultAsync();
    }

    public async Task<IQueryable<Ornament>> GetOrnamentsAsync()
    {
        var id = await GetIdAsync();
        return db.Ornaments.Where(ornament => ornament.CollectionId == id);
    }

    public async Task<IQueryable<Series>> GetSeriesAsync()
    {
        var id = await GetIdAsync();
        return db.Series.Where(series => series.CollectionId == id);
    }
}
