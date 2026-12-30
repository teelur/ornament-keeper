using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrnamentKeeper.Api.Accounts;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Tests;

public class AccountTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Password = "paper snowflake lane";
    private const string NewPassword = "wooden sleigh bells";

    private static string NewUsername() => $"{Guid.NewGuid():N}"[..20];

    private async Task<T> WithScope<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    private Task<IdentityResult> Create(string username, string password = Password) =>
        WithScope(services =>
            services.GetRequiredService<AccountService>().CreateAsync(username, password)
        );

    private Task<IdentityResult> Reset(string username, string password) =>
        WithScope(services =>
            services.GetRequiredService<AccountService>().ResetPasswordAsync(username, password)
        );

    private async Task<string> NewAccount()
    {
        var username = NewUsername();
        Assert.True((await Create(username)).Succeeded);
        return username;
    }

    private HttpClient NewClient()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");
        return client;
    }

    private static Task<HttpResponseMessage> SignIn(
        HttpClient client,
        string? username,
        string? password = Password
    ) => client.PostAsJsonAsync("/api/auth/sign-in", new { username, password });

    private static async Task<HttpStatusCode> Me(HttpClient client) =>
        (await client.GetAsync("/api/auth/me")).StatusCode;

    [Fact]
    public async Task Signing_in_identifies_the_user()
    {
        var username = await NewAccount();
        var client = NewClient();

        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(client, username)).StatusCode);

        var me = await client.GetFromJsonAsync<Dictionary<string, object>>("/api/auth/me");
        Assert.Equal(username, me!["username"].ToString());
    }

    [Fact]
    public async Task Sign_in_ignores_username_case_and_surrounding_spaces()
    {
        var username = await NewAccount();

        var response = await SignIn(NewClient(), $" {username.ToUpperInvariant()} ");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task The_cookie_is_protected_and_lasts()
    {
        var response = await SignIn(NewClient(), await NewAccount());

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("; secure", cookie);
        Assert.Contains("; httponly", cookie);
        Assert.Contains("; samesite=strict", cookie);
        Assert.Contains("; expires=", cookie);
    }

    [Fact]
    public async Task Signing_out_ends_the_session()
    {
        var client = NewClient();
        await SignIn(client, await NewAccount());

        var response = await client.PostAsync("/api/auth/sign-out", null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, await Me(client));
    }

    [Fact]
    public async Task Signed_out_requests_are_rejected_without_a_redirect()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, await Me(NewClient()));
    }

    [Fact]
    public async Task Only_the_expected_endpoints_work_signed_out()
    {
        // Starts the server, which is what registers its endpoints.
        await Me(NewClient());

        var open = factory
            .Services.GetRequiredService<EndpointDataSource>()
            .Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint =>
                endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null
                || endpoint.Metadata.GetMetadata<IAuthorizeData>() is null
            )
            .Select(endpoint => endpoint.RoutePattern.RawText!.TrimStart('/'))
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(
            ["api/auth/password-link", "api/auth/set-password", "api/auth/sign-in", "api/auth/sign-in/code", "api/health", "api/{**path}", "{*path:nonfile}"],
            open
        );
    }

    [Fact]
    public async Task Wrong_password_and_unknown_username_look_the_same()
    {
        var wrongPassword = await SignIn(NewClient(), await NewAccount(), "not the password");
        var unknownUsername = await SignIn(NewClient(), NewUsername());

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUsername.StatusCode);
        Assert.Equal(await Detail(wrongPassword), await Detail(unknownUsername));

        static async Task<string> Detail(HttpResponseMessage response) =>
            (await response.Content.ReadFromJsonAsync<Dictionary<string, object>>())!["detail"]
                .ToString()!;
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("someone", null)]
    public async Task Incomplete_sign_ins_are_rejected(string? username, string? password)
    {
        var response = await SignIn(NewClient(), username, password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_for_a_while()
    {
        var username = await NewAccount();
        var client = NewClient();
        for (var i = 0; i < 4; i++)
        {
            await SignIn(client, username, "not the password");
        }
        Assert.False(await IsLockedOut());

        await SignIn(client, username, "not the password");

        Assert.True(await IsLockedOut());
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(client, username)).StatusCode);

        // Pretend the 15 minutes have passed.
        await WithScope(async services =>
        {
            var users = services.GetRequiredService<UserManager<AppUser>>();
            var user = await users.FindByNameAsync(username);
            Assert.InRange(
                user!.LockoutEnd!.Value - DateTimeOffset.UtcNow,
                TimeSpan.FromMinutes(14),
                TimeSpan.FromMinutes(15)
            );
            return await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddSeconds(-1));
        });
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(client, username)).StatusCode);

        Task<bool> IsLockedOut() =>
            WithScope(async services =>
            {
                var users = services.GetRequiredService<UserManager<AppUser>>();
                return await users.IsLockedOutAsync((await users.FindByNameAsync(username))!);
            });
    }

    [Fact]
    public async Task Changes_without_the_custom_header_are_rejected()
    {
        var username = await NewAccount();
        var signedIn = NewClient();
        await SignIn(signedIn, username);
        signedIn.DefaultRequestHeaders.Remove(ForgedRequestProtection.HeaderName);

        var signOut = await signedIn.PostAsync("/api/auth/sign-out", null);
        var signIn = await SignIn(factory.CreateClient(), username);

        Assert.Equal(HttpStatusCode.Forbidden, signOut.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, signIn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await Me(signedIn));
    }

    [Fact]
    public async Task Resetting_a_password_replaces_it_and_ends_existing_sessions()
    {
        var username = await NewAccount();
        var client = NewClient();
        await SignIn(client, username);

        Assert.True((await Reset(username, NewPassword)).Succeeded);

        Assert.Equal(HttpStatusCode.Unauthorized, await Me(client));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(client, username)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SignIn(client, username, NewPassword)).StatusCode
        );
    }

    [Fact]
    public async Task Resetting_a_password_unlocks_the_account()
    {
        var username = await NewAccount();
        var client = NewClient();
        for (var i = 0; i < 5; i++)
        {
            await SignIn(client, username, "not the password");
        }

        await Reset(username, NewPassword);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SignIn(client, username, NewPassword)).StatusCode
        );
    }

    [Fact]
    public async Task Each_account_gets_its_own_collection()
    {
        var usernames = new[] { await NewAccount(), await NewAccount() };

        var collections = await WithScope(services =>
            services
                .GetRequiredService<AppDbContext>()
                .Users.Where(user => usernames.Contains(user.UserName))
                .Select(user => user.Collection.Id)
                .ToListAsync()
        );

        Assert.Equal(2, collections.Distinct().Count());
    }

    [Fact]
    public async Task Accounts_need_a_new_valid_username_and_a_long_password()
    {
        var username = await NewAccount();

        Assert.False((await Create(username.ToUpperInvariant())).Succeeded);
        Assert.False((await Create("not a username")).Succeeded);
        Assert.False((await Create(NewUsername(), "too short")).Succeeded);
    }

    [Fact]
    public async Task Commands_create_accounts_and_reset_passwords()
    {
        var username = NewUsername();

        Assert.Equal(0, await Run(["create-account", username], Password, Password));
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(NewClient(), username)).StatusCode);

        Assert.Equal(0, await Run(["reset-password", username], NewPassword, NewPassword));
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SignIn(NewClient(), username, NewPassword)).StatusCode
        );
    }

    [Fact]
    public async Task Commands_report_mistakes()
    {
        Assert.Equal(1, await Run(["create-account"]));
        Assert.Equal(1, await Run(["create-account", NewUsername()], Password, NewPassword));
        Assert.Equal(1, await Run(["create-account", NewUsername()], "too short", "too short"));
        Assert.Equal(1, await Run(["reset-password", NewUsername()], Password, Password));
    }

    private Task<int> Run(string[] args, params string[] passwords)
    {
        var answers = new Queue<string>(passwords);
        return AccountCommands.RunAsync(
            args,
            factory.Services,
            _ => answers.Dequeue(),
            TextWriter.Null
        );
    }
}
