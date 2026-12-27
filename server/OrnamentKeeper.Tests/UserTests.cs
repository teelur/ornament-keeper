using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrnamentKeeper.Api.Accounts;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Tests;

public class UserTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "paper snowflake lane";
    private const string NewPassword = "wooden sleigh bells";

    private record UserRow(Guid Id, string Email, bool IsAdmin, bool HasPassword, int OrnamentCount);

    private record Me(string Email, bool IsAdmin);

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private static async Task<UserRow> Find(HttpClient admin, string email) =>
        (await admin.GetFromJsonAsync<List<UserRow>>("/api/users"))!.Single(u => u.Email == email);

    private async Task<UserRow> Add(HttpClient admin)
    {
        var email = NewEmail();
        var response = await admin.PostAsJsonAsync("/api/users", new { email });
        Assert.Equal(HttpStatusCode.NoContent, (await SetPassword(await Token(response), Password)).StatusCode);
        return await Find(admin, email);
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

    private async Task<(HttpClient, HttpStatusCode)> SignIn(string email, string password)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");
        var response = await client.PostAsJsonAsync("/api/auth/sign-in", new { email, password });
        return (client, response.StatusCode);
    }

    [Fact]
    public async Task Admins_add_ordinary_users_who_can_sign_in()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        Assert.True((await admin.GetFromJsonAsync<Me>("/api/auth/me"))!.IsAdmin);

        var added = await Add(admin);

        Assert.False(added.IsAdmin);
        var (client, status) = await SignIn(added.Email, Password);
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
                await client.PostAsJsonAsync("/api/users", new { email = NewEmail() }),
                await client.PostAsync($"/api/users/{target.Id}/password-link", null),
                await client.DeleteAsync($"/api/users/{target.Id}"),
            ];
            Assert.All(responses, response => Assert.Equal(expected, response.StatusCode));
        }
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(target.Email, Password)).Item2);
    }

    [Fact]
    public async Task Sending_isAdmin_does_not_make_an_admin()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var email = NewEmail();
        await admin.PostAsJsonAsync("/api/users", new { email, isAdmin = true });
        Assert.False((await Find(admin, email)).IsAdmin);
    }

    [Fact]
    public async Task A_new_user_can_only_sign_in_after_choosing_a_password()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var email = NewEmail();
        var token = await Token(await admin.PostAsJsonAsync("/api/users", new { email }));
        Assert.False((await Find(admin, email)).HasPassword);
        foreach (var guess in new[] { "", Password, token })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(email, guess)).Item2);
        }

        var client = NewClient();
        var check = await client.PostAsJsonAsync("/api/auth/password-link", new { token });
        Assert.Contains(email, await check.Content.ReadAsStringAsync());
        await client.PostAsJsonAsync("/api/auth/set-password", new { token, password = Password });

        Assert.Equal(email, (await client.GetFromJsonAsync<Me>("/api/auth/me"))!.Email);
        Assert.True((await Find(admin, email)).HasPassword);
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(email, Password)).Item2);
    }

    [Fact]
    public async Task A_link_replaces_the_password_ends_sessions_and_unlocks()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var user = await Add(admin);
        var (session, _) = await SignIn(user.Email, Password);
        var token = await NewLink(admin, user.Id);
        Assert.Equal(HttpStatusCode.OK, (await session.GetAsync("/api/auth/me")).StatusCode);
        for (var i = 0; i < 5; i++)
        {
            await SignIn(user.Email, "not the password");
        }

        await SetPassword(token, NewPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(user.Email, Password)).Item2);
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(user.Email, NewPassword)).Item2);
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
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(user.Email, NewPassword)).Item2);
    }

    [Fact]
    public async Task The_reset_command_cancels_the_link()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var user = await Add(admin);
        var token = await NewLink(admin, user.Id);
        await AccountCommands.RunAsync(["reset-password", user.Email], factory.Services, _ => NewPassword, TextWriter.Null);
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
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(user.Email, Password)).Item2);
    }

    [Fact]
    public async Task Removing_a_user_removes_their_collection_and_nobody_elses()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var (removed, kept) = (await Add(admin), await Add(admin));
        foreach (var user in new[] { removed, kept })
        {
            var (client, _) = await SignIn(user.Email, Password);
            var series = await client.PostAsJsonAsync("/api/series", new { name = "Frosty Friends" });
            var seriesId = (await series.Content.ReadFromJsonAsync<Row>())!.Id;
            var added = await client.PostAsJsonAsync("/api/ornaments", new { name = "Frosty", seriesId });
            var id = (await added.Content.ReadFromJsonAsync<Row>())!.Id;
            var photo = new ByteArrayContent(File.ReadAllBytes("Files/sideways-with-location.heic"));
            (await client.PutAsync($"/api/ornaments/{id}/photo", photo)).EnsureSuccessStatusCode();
        }
        Assert.Equal(1, (await Find(admin, removed.Email)).OrnamentCount);
        var filesBefore = Directory.GetFiles(factory.PhotoFolder).Length;
        var (session, _) = await SignIn(removed.Email, Password);

        var response = await admin.DeleteAsync($"/api/users/{removed.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(filesBefore - 2, Directory.GetFiles(factory.PhotoFolder).Length);
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.GetAsync("/api/ornaments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(removed.Email, Password)).Item2);
        Assert.Equal(1, (await Find(admin, kept.Email)).OrnamentCount);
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
        var me = await Find(admin, (await admin.GetFromJsonAsync<Me>("/api/auth/me"))!.Email);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/users/{me.Id}")).StatusCode);
        Assert.True((await Find(admin, me.Email)).IsAdmin);
    }

    [Fact]
    public async Task Mistakes_are_explained_by_field()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var taken = (await Add(admin)).Email.ToUpperInvariant();
        foreach (var (email, message) in new[]
            {
                (taken, "This email already has an account."),
                ("not an email", "Enter a valid email address."),
                ("", "Enter a valid email address."),
                (new string('a', 300) + "@example.com", "Use 256 characters or fewer."),
            })
        {
            await AssertProblem(await admin.PostAsJsonAsync("/api/users", new { email }), "email", message);
        }

        var token = await Token(await admin.PostAsJsonAsync("/api/users", new { email = NewEmail() }));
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
        var email = NewEmail();
        var code = await AccountCommands.RunAsync(["create-admin", email], factory.Services, _ => Password, TextWriter.Null);
        Assert.Equal(0, code);
        var (client, _) = await SignIn(email, Password);
        Assert.True((await client.GetFromJsonAsync<Me>("/api/auth/me"))!.IsAdmin);
    }
}
