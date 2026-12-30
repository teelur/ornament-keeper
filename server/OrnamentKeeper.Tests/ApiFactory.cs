using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OrnamentKeeper.Api.Accounts;
using Testcontainers.PostgreSql;

namespace OrnamentKeeper.Tests;

/// <summary>Runs the real API against a throwaway PostgreSQL container.</summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public PostgreSqlContainer Database { get; } = new PostgreSqlBuilder("postgres:18").Build();

    public string PhotoFolder { get; } = Directory.CreateTempSubdirectory("ornament-photos-").FullName;

    public ApiFactory() => ClientOptions.BaseAddress = new Uri("https://localhost");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Production settings, so the tests cover the real cookie rules.
        builder.UseEnvironment("Production");
        builder.UseSetting("ConnectionStrings:Default", Database.GetConnectionString());
        builder.UseSetting("Photos:Path", PhotoFolder);
        // Every test client counts as the same visitor. SignInLimitTests covers the limit itself.
        builder.UseSetting("SignInLimit:Tries", "100000");
        // Check on every request whether a session has been ended, instead of once a minute.
        builder.ConfigureTestServices(services =>
            services.PostConfigure<SecurityStampValidatorOptions>(options =>
                options.ValidationInterval = TimeSpan.Zero
            )
        );
    }

    /// <summary>A client signed in to a new account with an empty collection.</summary>
    public async Task<HttpClient> CreateSignedInClientAsync(bool isAdmin = false)
    {
        var username = $"{Guid.NewGuid():N}"[..20];
        const string password = "paper snowflake lane";
        await using (var scope = Services.CreateAsyncScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
            Assert.True((await accounts.CreateAsync(username, password, isAdmin)).Succeeded);
        }

        var client = CreateClient();
        client.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");
        var response = await client.PostAsJsonAsync("/api/auth/sign-in", new { username, password });
        response.EnsureSuccessStatusCode();
        // Admins need it for the admin pages.
        if (isAdmin)
        {
            await Authenticator.TurnOnAsync(client, password);
        }
        return client;
    }

    public Task InitializeAsync() => Database.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
        await Database.DisposeAsync();
        Directory.Delete(PhotoFolder, recursive: true);
    }
}
