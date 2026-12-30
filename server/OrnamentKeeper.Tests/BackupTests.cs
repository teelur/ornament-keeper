using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Tests;

public class BackupTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private record Run(DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, bool? Succeeded);

    private record Status(Run? Latest, Run? LastSuccess);

    [Fact]
    public async Task Only_admins_see_or_ask_for_backups()
    {
        var other = await factory.CreateSignedInClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsync("/api/backups", null)).StatusCode);
    }

    [Fact]
    public async Task Asking_twice_leaves_one_request_until_it_is_finished()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        (await admin.PostAsync("/api/backups", null)).EnsureSuccessStatusCode();
        (await admin.PostAsync("/api/backups", null)).EnsureSuccessStatusCode();

        Assert.Equal(1, await db.BackupRuns.CountAsync());
        var waiting = (await admin.GetFromJsonAsync<Status>("/api/backups"))!;
        Assert.Null(waiting.Latest!.StartedAt);
        Assert.Null(waiting.LastSuccess);

        // What the backup service does.
        await db.Database.ExecuteSqlAsync(
            $"""UPDATE "BackupRuns" SET "StartedAt" = now(), "FinishedAt" = now(), "Succeeded" = true"""
        );
        Assert.True((await admin.GetFromJsonAsync<Status>("/api/backups"))!.LastSuccess!.Succeeded);

        (await admin.PostAsync("/api/backups", null)).EnsureSuccessStatusCode();
        Assert.Equal(2, await db.BackupRuns.CountAsync());
    }
}
