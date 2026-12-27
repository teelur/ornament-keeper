using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OrnamentKeeper.Api.Accounts;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Tests;

public class UserTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "paper snowflake lane";
    private const string NewPassword = "wooden sleigh bells";

    private record UserRow(Guid Id, string Username, bool IsAdmin, bool HasPassword, int OrnamentCount);

    private record Me(string Username, bool IsAdmin);

    private static string NewUsername() => $"{Guid.NewGuid():N}"[..20];

    private static async Task<UserRow> Find(HttpClient admin, string username) =>
        (await admin.GetFromJsonAsync<List<UserRow>>("/api/users"))!.Single(u => u.Username == username);

    private async Task<UserRow> Add(HttpClient admin)
    {
        var username = NewUsername();
        var response = await admin.PostAsJsonAsync("/api/users", new { username });
        Assert.Equal(HttpStatusCode.NoContent, (await SetPassword(await Token(response), Password)).StatusCode);
        return await Find(admin, username);
    }

    private record Link(string Token);

    private static async Task<string> Token(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Link>())!.Token;
    }

    private static async Task<string> NewLink(HttpClient admin, Guid userId) =>
        await Token(await admin.PostAsync($"/api/users/{userId}/password-link", null));

    private HttpClient NewClient()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");
        return client;
    }

    private Task<HttpResponseMessage> SetPassword(string? token, string? password) =>
        NewClient().PostAsJsonAsync("/api/auth/set-password", new { token, password });

    private async Task<(HttpClient, HttpStatusCode)> SignIn(string username, string password)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");
        var response = await client.PostAsJsonAsync("/api/auth/sign-in", new { username, password });
        return (client, response.StatusCode);
    }

    [Fact]
    public async Task Admins_add_ordinary_users_who_can_sign_in()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        Assert.True((await admin.GetFromJsonAsync<Me>("/api/auth/me"))!.IsAdmin);

        var added = await Add(admin);

        Assert.False(added.IsAdmin);
        var (client, status) = await SignIn(added.Username, Password);
        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.False((await client.GetFromJsonAsync<Me>("/api/auth/me"))!.IsAdmin);
    }

    [Fact]
    public async Task Others_cannot_manage_users()
    {
        var target = await Add(await factory.CreateSignedInClientAsync(isAdmin: true));
        var ordinary = await factory.CreateSignedInClientAsync();
        var signedOut = factory.CreateClient();
        signedOut.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");

        foreach (var (client, expected) in new[]
            {
                (ordinary, HttpStatusCode.Forbidden),
                (signedOut, HttpStatusCode.Unauthorized),
            })
        {
            HttpResponseMessage[] responses =
            [
                await client.GetAsync("/api/users"),
                await client.PostAsJsonAsync("/api/users", new { username = NewUsername() }),
                await client.PostAsync($"/api/users/{target.Id}/password-link", null),
                await client.DeleteAsync($"/api/users/{target.Id}"),
            ];
            Assert.All(responses, response => Assert.Equal(expected, response.StatusCode));
        }
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(target.Username, Password)).Item2);
    }

    [Fact]
    public async Task Sending_isAdmin_does_not_make_an_admin()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var username = NewUsername();
        await admin.PostAsJsonAsync("/api/users", new { username, isAdmin = true });
        Assert.False((await Find(admin, username)).IsAdmin);
    }

    [Fact]
    public async Task A_new_user_can_only_sign_in_after_choosing_a_password()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var username = NewUsername();
        var token = await Token(await admin.PostAsJsonAsync("/api/users", new { username }));
        Assert.False((await Find(admin, username)).HasPassword);
        foreach (var guess in new[] { "", Password, token })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(username, guess)).Item2);
        }

        var client = NewClient();
        var check = await client.PostAsJsonAsync("/api/auth/password-link", new { token });
        Assert.Contains(username, await check.Content.ReadAsStringAsync());
        await client.PostAsJsonAsync("/api/auth/set-password", new { token, password = Password });

        Assert.Equal(username, (await client.GetFromJsonAsync<Me>("/api/auth/me"))!.Username);
        Assert.True((await Find(admin, username)).HasPassword);
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(username, Password)).Item2);
    }

    [Fact]
    public async Task A_link_replaces_the_password_ends_sessions_and_unlocks()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var user = await Add(admin);
        var (session, _) = await SignIn(user.Username, Password);
        var token = await NewLink(admin, user.Id);
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/api/auth/me")).StatusCode);
        for (var i = 0; i < 5; i++)
        {
            await SignIn(user.Username, "not the password");
        }

        await SetPassword(token, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(user.Username, Password)).Item2);
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(user.Username, NewPassword)).Item2);
    }

    [Fact]
    public async Task Links_work_once_and_a_refused_password_does_not_use_them_up()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var user = await Add(admin);
        var token = await NewLink(admin, user.Id);

        Assert.Equal(HttpStatusCode.BadRequest, (await SetPassword(token, "too short")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SetPassword(token, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await SetPassword(token, Password)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(user.Username, NewPassword)).Item2);
    }

    [Fact]
    public async Task The_reset_command_cancels_the_link()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var user = await Add(admin);
        var token = await NewLink(admin, user.Id);
        await AccountCommands.RunAsync(["reset-password", user.Username], factory.Services, _ => NewPassword, TextWriter.Null);
        Assert.Equal(HttpStatusCode.Gone, (await SetPassword(token, Password)).StatusCode);
    }

    [Fact]
    public async Task Using_a_link_many_times_at_once_works_only_once()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var token = await NewLink(admin, (await Add(admin)).Id);
        var responses = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(i => SetPassword(token, $"{NewPassword} {i}"))
        );
        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(7, responses.Count(response => response.StatusCode == HttpStatusCode.Gone));
    }

    [Fact]
    public async Task Replaced_expired_and_made_up_links_do_nothing()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var user = await Add(admin);
        var replaced = await NewLink(admin, user.Id);
        var expired = await NewLink(admin, user.Id);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await db.Users.SingleAsync(u => u.Id == user.Id);
            Assert.DoesNotContain(expired, stored.PasswordLinkHash!);
            Assert.InRange(stored.PasswordLinkExpiresAt!.Value - DateTimeOffset.UtcNow, TimeSpan.FromDays(6.9), TimeSpan.FromDays(7));
            stored.PasswordLinkExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await db.SaveChangesAsync();
        }

        foreach (var token in new[] { replaced, expired, "made up", "", null })
        {
            var check = await NewClient().PostAsJsonAsync("/api/auth/password-link", new { token });
            Assert.Equal(HttpStatusCode.Gone, check.StatusCode);
            Assert.Equal(HttpStatusCode.Gone, (await SetPassword(token, NewPassword)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(user.Username, Password)).Item2);
    }

    [Fact]
    public async Task Removing_a_user_removes_their_collection_and_nobody_elses()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var (removed, kept) = (await Add(admin), await Add(admin));
        foreach (var user in new[] { removed, kept })
        {
            var (client, _) = await SignIn(user.Username, Password);
            var series = await client.PostAsJsonAsync("/api/series", new { name = "Frosty Friends" });
            var seriesId = (await series.Content.ReadFromJsonAsync<Row>())!.Id;
            var added = await client.PostAsJsonAsync("/api/ornaments", new { name = "Frosty", seriesId });
            var id = (await added.Content.ReadFromJsonAsync<Row>())!.Id;
            var photo = new ByteArrayContent(File.ReadAllBytes("Files/sideways-with-location.heic"));
            (await client.PutAsync($"/api/ornaments/{id}/photo", photo)).EnsureSuccessStatusCode();
        }
        Assert.Equal(1, (await Find(admin, removed.Username)).OrnamentCount);
        var filesBefore = Directory.GetFiles(factory.PhotoFolder).Length;
        var (session, _) = await SignIn(removed.Username, Password);

        var response = await admin.DeleteAsync($"/api/users/{removed.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(filesBefore - 2, Directory.GetFiles(factory.PhotoFolder).Length);
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/api/ornaments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(removed.Username, Password)).Item2);
        Assert.Equal(1, (await Find(admin, kept.Username)).OrnamentCount);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(await db.Users.CountAsync(), await db.Collections.CountAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/users/{removed.Id}")).StatusCode);
    }

    private record Row(Guid Id);

    [Fact]
    public async Task Admins_cannot_remove_themselves()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var me = await Find(admin, (await admin.GetFromJsonAsync<Me>("/api/auth/me"))!.Username);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/users/{me.Id}")).StatusCode);
        Assert.True((await Find(admin, me.Username)).IsAdmin);
    }

    [Fact]
    public async Task Two_admins_cannot_remove_each_other()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<AppDbContext>().Users;
        for (var i = 0; i < 5; i++)
        {
            await users.ExecuteUpdateAsync(set => set.SetProperty(u => u.IsAdmin, false));
            var clients = new[]
            {
                await factory.CreateSignedInClientAsync(isAdmin: true),
                await factory.CreateSignedInClientAsync(isAdmin: true),
            };
            var admins = (await clients[0].GetFromJsonAsync<List<UserRow>>("/api/users"))!
                .Where(u => u.IsAdmin)
                .ToList();
            var first = (await clients[0].GetFromJsonAsync<Me>("/api/auth/me"))!.Username;
            var ids = admins.OrderBy(u => u.Username == first).Select(u => u.Id).ToList();

            var responses = await Task.WhenAll(
                clients.Select((client, n) => client.DeleteAsync($"/api/users/{ids[n]}"))
            );

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
            Assert.Equal(1, await users.CountAsync(u => u.IsAdmin));
        }
    }

    [Fact]
    public async Task A_removed_account_is_signed_out_before_the_next_session_check()
    {
        await using var slowChecks = factory.WithWebHostBuilder(host =>
            host.ConfigureTestServices(services =>
                services.PostConfigure<SecurityStampValidatorOptions>(options =>
                    options.ValidationInterval = TimeSpan.FromHours(1)
                )
            )
        );
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var user = await Add(admin);
        var client = slowChecks.CreateClient();
        client.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");
        await client.PostAsJsonAsync("/api/auth/sign-in", new { username = user.Username, password = Password });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/ornaments")).StatusCode);

        await admin.DeleteAsync($"/api/users/{user.Id}");

        foreach (var url in new[] { "ornaments", "series", $"photos/{Guid.NewGuid()}/full" })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/api/{url}")).StatusCode);
        }
    }

    [Fact]
    public async Task Email_addresses_become_different_usernames()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(factory.Database.GetConnectionString().Replace("Database=postgres", "Database=old"))
            .Options;
        await using var db = new AppDbContext(options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("20261227175523_AddPasswordLinks");
        foreach (var email in new[] { "sam@a.example", "Sam@b.example", "sam2@c.example", "+@d.example" })
        {
            db.Users.Add(new AppUser
            {
                UserName = email,
                NormalizedUserName = email.ToUpperInvariant(),
                Collection = new Collection(),
            });
        }
        await db.SaveChangesAsync();

        await migrator.MigrateAsync();

        var names = await db.Users.AsNoTracking().Select(u => u.UserName!).ToListAsync();
        Assert.Equal(4, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(names, name => Assert.Matches("^(sam)?[0-9]*$", name.ToLowerInvariant()));
        Assert.DoesNotContain("", names);
    }

    [Fact]
    public async Task Mistakes_are_explained_by_field()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var taken = (await Add(admin)).Username.ToUpperInvariant();
        await AssertProblem(
            await admin.PostAsJsonAsync("/api/users", new { username = taken }),
            "username",
            "This username is taken."
        );
        foreach (var username in new[]
            {
                null,
                "",
                "ab",
                new string('a', 31),
                "two words",
                "mom@example.com",
                ".mom",
                "mom\nmom",
                "mömmy",
            })
        {
            await AssertProblem(
                await admin.PostAsJsonAsync("/api/users", new { username }),
                "username",
                "Use 3 to 30 letters, numbers, dots, dashes or underscores. Start with a letter or number."
            );
        }
        foreach (var username in new[] { NewUsername()[..3], $"M.o_m-{NewUsername()}xyz1" })
        {
            await Token(await admin.PostAsJsonAsync("/api/users", new { username }));
        }

        var token = await Token(await admin.PostAsJsonAsync("/api/users", new { username = NewUsername() }));
        await AssertProblem(await SetPassword(token, "too short"), "password", "Use at least 12 characters.");
        await AssertProblem(await SetPassword(token, null), "password", "Use at least 12 characters.");

        static async Task AssertProblem(HttpResponseMessage response, string field, string message)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var problem = await response.Content.ReadFromJsonAsync<Problem>();
            Assert.Equal([message], problem!.Errors[field]);
        }
    }

    private record Problem(Dictionary<string, string[]> Errors);

    [Fact]
    public async Task The_command_creates_an_admin()
    {
        var username = NewUsername();
        var code = await AccountCommands.RunAsync(["create-admin", username], factory.Services, _ => Password, TextWriter.Null);
        Assert.Equal(0, code);
        var (client, _) = await SignIn(username, Password);
        Assert.True((await client.GetFromJsonAsync<Me>("/api/auth/me"))!.IsAdmin);
    }
}
