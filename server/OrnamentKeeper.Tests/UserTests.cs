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

    private record UserRow(Guid Id, string Email, bool IsAdmin, int OrnamentCount);

    private record Me(string Email, bool IsAdmin);

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private static async Task<UserRow> Find(HttpClient admin, string email) =>
        (await admin.GetFromJsonAsync<List<UserRow>>("/api/users"))!.Single(u => u.Email == email);

    private static async Task<UserRow> Add(HttpClient admin)
    {
        var email = NewEmail();
        var response = await admin.PostAsJsonAsync("/api/users", new { email, password = Password });
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return await Find(admin, email);
    }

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
                await client.PostAsJsonAsync("/api/users", new { email = NewEmail(), password = Password }),
                await client.PutAsJsonAsync($"/api/users/{target.Id}/password", new { password = NewPassword }),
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
        await admin.PostAsJsonAsync("/api/users", new { email, password = Password, isAdmin = true });
        Assert.False((await Find(admin, email)).IsAdmin);
    }

    [Fact]
    public async Task Resetting_a_password_replaces_it_and_ends_sessions()
    {
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var user = await Add(admin);
        var (client, _) = await SignIn(user.Email, Password);

        var response = await admin.PutAsJsonAsync($"/api/users/{user.Id}/password", new { password = NewPassword });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(user.Email, Password)).Item2);
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(user.Email, NewPassword)).Item2);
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
        foreach (var (email, password, field, message) in new[]
            {
                (taken, Password, "email", "This email already has an account."),
                ("not an email", Password, "email", "Enter a valid email address."),
                ("", Password, "email", "Enter a valid email address."),
                (new string('a', 300) + "@example.com", Password, "email", "Use 256 characters or fewer."),
                (NewEmail(), "too short", "password", "Use at least 12 characters."),
                (NewEmail(), null, "password", "Use at least 12 characters."),
            })
        {
            var response = await admin.PostAsJsonAsync("/api/users", new { email, password });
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
