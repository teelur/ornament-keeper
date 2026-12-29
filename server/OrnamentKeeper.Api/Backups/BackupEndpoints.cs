using Microsoft.EntityFrameworkCore;
using OrnamentKeeper.Api.Accounts;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Backups;

/// <summary>Lets admins see how backups are going, and ask for one.</summary>
public static class BackupEndpoints
{
    private record BackupStatus(BackupRun? Latest, BackupRun? LastSuccess);

    public static void MapBackupEndpoints(this IEndpointRouteBuilder api)
    {
        var backups = api.MapGroup("/backups").AddEndpointFilter(AdminOnly.RequireAsync);
        backups.MapGet("/", GetAsync);
        backups.MapPost("/", RequestAsync);
    }

    private static async Task<BackupStatus> GetAsync(AppDbContext db)
    {
        var newestFirst = db.BackupRuns.AsNoTracking().OrderByDescending(run => run.RequestedAt);
        return new BackupStatus(
            await newestFirst.FirstOrDefaultAsync(),
            await newestFirst.FirstOrDefaultAsync(run => run.Succeeded == true)
        );
    }

    /// <summary>Does nothing when a backup is already waiting or running.</summary>
    private static async Task<IResult> RequestAsync(AppDbContext db)
    {
        if (!await db.BackupRuns.AnyAsync(run => run.FinishedAt == null))
        {
            db.BackupRuns.Add(new BackupRun());
            await db.SaveChangesAsync();
        }
        return Results.NoContent();
    }
}
