using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Tests;

public class SkeletonTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private record Health(string Status, Dictionary<string, string> Checks);

    [Fact]
    public async Task Health_reports_the_database_as_healthy()
    {
        var response = await factory.CreateClient().GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var health = await response.Content.ReadFromJsonAsync<Health>();
        Assert.Equal("Healthy", health!.Status);
        Assert.Equal("Healthy", health.Checks["database"]);
    }

    [Fact]
    public async Task Migrations_are_applied_at_startup()
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<AppDbContext>().Database;

        Assert.NotEmpty(await database.GetAppliedMigrationsAsync());
        Assert.Empty(await database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task Unknown_api_routes_return_not_found()
    {
        var response = await factory.CreateClient().GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

public class DatabaseOutageTests
{
    [Fact]
    public async Task Health_reports_unavailable_when_the_database_stops()
    {
        var factory = new ApiFactory();
        await factory.InitializeAsync();
        try
        {
            var client = factory.CreateClient();
            await factory.Database.StopAsync();

            var response = await client.GetAsync("/api/health");

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        }
        finally
        {
            await ((IAsyncLifetime)factory).DisposeAsync();
        }
    }
}
