using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using OrnamentKeeper.Api.Accounts;

namespace OrnamentKeeper.Tests;

public class TwoFactorTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "paper snowflake lane";

    private record Me(string Username, bool IsAdmin, bool HasTwoFactor);

    private record Account(Guid Id, string Username, bool HasTwoFactor);

    private record Link(string Token);

    private HttpClient NewClient()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");
        return client;
    }

    private async Task<string> NewAccount(bool isAdmin = false)
    {
        var username = $"{Guid.NewGuid():N}"[..20];
        await using var scope = factory.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        Assert.True((await accounts.CreateAsync(username, Password, isAdmin)).Succeeded);
        return username;
    }

    /// <summary>A new account with two-step sign-in on, and a session that turned it on.</summary>
    private async Task<(string Username, string Secret, string[] RecoveryCodes, HttpClient Session)> NewProtectedAccount()
    {
        var username = await NewAccount();
        var session = NewClient();
        (await SignIn(session, username)).EnsureSuccessStatusCode();
        var (secret, codes) = await Authenticator.TurnOnAsync(session, Password);
        return (username, secret, codes, session);
    }

    private static Task<HttpResponseMessage> SignIn(HttpClient client, string username) =>
        client.PostAsJsonAsync("/api/auth/sign-in", new { username, password = Password });

    private static async Task<HttpStatusCode> SendCode(HttpClient client, string code) =>
        (await client.PostAsJsonAsync("/api/auth/sign-in/code", new { code })).StatusCode;

    private static async Task<HttpStatusCode> Status(HttpClient client) =>
        (await client.GetAsync("/api/auth/me")).StatusCode;

    private static string WrongCode(string secret) =>
        Authenticator.Code(secret) == "000000" ? "111111" : "000000";

    [Fact]
    public async Task The_password_alone_does_not_sign_in()
    {
        var (username, secret, _, _) = await NewProtectedAccount();
        var client = NewClient();

        var response = await SignIn(client, username);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"needsCode\":true", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(client));

        Assert.Equal(HttpStatusCode.Unauthorized, await SendCode(client, WrongCode(secret)));
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(client));

        Assert.Equal(HttpStatusCode.NoContent, await SendCode(client, Authenticator.Code(secret)));
        Assert.True((await client.GetFromJsonAsync<Me>("/api/auth/me"))!.HasTwoFactor);
    }

    [Fact]
    public async Task A_code_needs_the_password_first()
    {
        var (_, secret, _, _) = await NewProtectedAccount();

        Assert.Equal(HttpStatusCode.Gone, await SendCode(NewClient(), Authenticator.Code(secret)));
    }

    [Fact]
    public async Task A_recovery_code_works_once_and_stays_signed_in()
    {
        var (username, _, codes, _) = await NewProtectedAccount();
        var client = NewClient();
        await SignIn(client, username);

        var response = await client.PostAsJsonAsync(
            "/api/auth/sign-in/code",
            new { code = $" {codes[0].ToLowerInvariant()} " }
        );

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains(
            response.Headers.GetValues("Set-Cookie"),
            cookie => cookie.StartsWith("ornament-keeper=") && cookie.Contains("expires=")
        );
        var again = NewClient();
        await SignIn(again, username);
        Assert.Equal(HttpStatusCode.Unauthorized, await SendCode(again, codes[0]));
        Assert.Equal(HttpStatusCode.NoContent, await SendCode(again, codes[1]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Wrong_codes_lock_the_account_even_with_the_password_in_between(bool recovery)
    {
        var (username, secret, codes, _) = await NewProtectedAccount();
        var client = NewClient();
        for (var i = 0; i < 5; i++)
        {
            await SignIn(client, username);
            await SendCode(client, recovery ? "AAAAA-AAAAA" : WrongCode(secret));
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(client, username)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Unauthorized,
            await SendCode(client, recovery ? codes[0] : Authenticator.Code(secret))
        );
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(client));
    }

    [Fact]
    public async Task Turning_it_on_ends_other_sessions_and_keeps_this_one()
    {
        var username = await NewAccount();
        var other = NewClient();
        var current = NewClient();
        await SignIn(other, username);
        await SignIn(current, username);

        await Authenticator.TurnOnAsync(current, Password);

        Assert.Equal(HttpStatusCode.OK, await Status(current));
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(other));
    }

    [Theory]
    [InlineData("setup")]
    [InlineData("recovery-codes")]
    [InlineData("disable")]
    public async Task Changing_it_needs_the_password(string action)
    {
        var (username, _, _, session) = await NewProtectedAccount();

        var response = await session.PostAsJsonAsync(
            $"/api/auth/two-factor/{action}",
            new { password = "not the password" }
        );

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignIn(NewClient(), username)).StatusCode);
    }

    [Fact]
    public async Task Turning_it_off_goes_back_to_the_password_alone()
    {
        var (username, _, _, session) = await NewProtectedAccount();

        var response = await session.PostAsJsonAsync("/api/auth/two-factor/disable", new { password = Password });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await Status(session));
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(NewClient(), username)).StatusCode);
    }

    [Fact]
    public async Task A_password_link_does_not_skip_the_code()
    {
        var (username, secret, _, _) = await NewProtectedAccount();
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var account = (await admin.GetFromJsonAsync<Account[]>("/api/users"))!.Single(a => a.Username == username);
        var link = await (await admin.PostAsync($"/api/users/{account.Id}/password-link", null))
            .Content.ReadFromJsonAsync<Link>();
        // Signed in as someone else, who must not stay signed in.
        var client = await factory.CreateSignedInClientAsync();

        var response = await client.PostAsJsonAsync(
            "/api/auth/set-password",
            new { token = link!.Token, password = Password }
        );

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await Status(client));
        Assert.Equal(HttpStatusCode.NoContent, await SendCode(client, Authenticator.Code(secret)));
        Assert.Equal(username, (await client.GetFromJsonAsync<Me>("/api/auth/me"))!.Username);
    }

    [Fact]
    public async Task An_admin_needs_it_to_use_the_admin_pages()
    {
        var username = await NewAccount(isAdmin: true);
        var admin = NewClient();
        await SignIn(admin, username);

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/backups")).StatusCode);

        await Authenticator.TurnOnAsync(admin, Password);

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/backups")).StatusCode);
    }

    [Fact]
    public async Task An_admin_can_turn_it_off_for_someone_locked_out_of_their_app()
    {
        var (username, _, _, session) = await NewProtectedAccount();
        var admin = await factory.CreateSignedInClientAsync(isAdmin: true);
        var account = (await admin.GetFromJsonAsync<Account[]>("/api/users"))!.Single(a => a.Username == username);
        Assert.True(account.HasTwoFactor);
        var ordinary = await factory.CreateSignedInClientAsync();
        var path = $"/api/users/{account.Id}/two-factor";
        Assert.Equal(HttpStatusCode.Forbidden, (await ordinary.DeleteAsync(path)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(path)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, await Status(session));
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(NewClient(), username)).StatusCode);
    }

    [Fact]
    public async Task A_command_turns_it_off()
    {
        var (username, _, _, _) = await NewProtectedAccount();
        var output = new StringWriter();

        var exitCode = await AccountCommands.RunAsync(
            ["turn-off-2fa", username],
            factory.Services,
            _ => throw new InvalidOperationException("No password is needed."),
            output
        );

        Assert.Equal(0, exitCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(NewClient(), username)).StatusCode);
    }
}
