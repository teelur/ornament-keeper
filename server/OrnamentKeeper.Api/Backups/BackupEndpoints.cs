using Microsoft.EntityFrameworkCore;
using OrnamentKeeper.Api.Accounts;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Backups;

/// <summary>Lets admins see how backups are going, and ask for one.</summary>
public static class BackupEndpoints
{
    private record BackupStatus(BackupRun? Latest, BackupRun? LastSuccess, BackupRun? LatestTest);

    public static void MapBackupEndpoints(this IEndpointRouteBuilder api)
    {
        var backups = api.MapGroup("/backups").AddEndpointFilter(AdminOnly.RequireAsync);
        backups.MapGet("/", GetAsync);
        backups.MapPost("/", (AppDbContext db) => RequestAsync(db, isTest: false));
        backups.MapPost("/test", (AppDbContext db) => RequestAsync(db, isTest: true));
    }

    private static async Task<BackupStatus> GetAsync(AppDbContext db)
    {
        var newestFirst = db.BackupRuns.AsNoTracking().OrderByDescending(run => run.RequestedAt);
        return new BackupStatus(
            await newestFirst.FirstOrDefaultAsync(run => !run.IsTest),
            await newestFirst.FirstOrDefaultAsync(run => !run.IsTest && run.Succeeded == true),
            await newestFirst.FirstOrDefaultAsync(run => run.IsTest)
        );
    }

    /// <summary>Does nothing when one of the same kind is already waiting or running.</summary>
    private static async Task<IResult> RequestAsync(AppDbContext db, bool isTest)
    {
        if (!await db.BackupRuns.AnyAsync(run => run.IsTest == isTest && run.FinishedAt == null))
        {
            db.BackupRuns.Add(new BackupRun { IsTest = isTest });
            await db.SaveChangesAsync();
        }
        return Results.NoContent();
    }
}
