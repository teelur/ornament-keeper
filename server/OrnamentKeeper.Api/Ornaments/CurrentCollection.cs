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
    private Guid UserId =>
        Guid.Parse(http.HttpContext!.User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public Task<Guid> GetIdAsync()
    {
        var userId = UserId;
        return db.Users.Where(user => user.Id == userId).Select(user => user.CollectionId).SingleAsync();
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
