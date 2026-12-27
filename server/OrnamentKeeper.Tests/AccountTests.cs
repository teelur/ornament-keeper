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

    private static string NewEmail() => $"{Guid.NewGuid():N}@example.com";

    private async Task<T> WithScope<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    private Task<IdentityResult> Create(string email, string password = Password) =>
        WithScope(services =>
            services.GetRequiredService<AccountService>().CreateAsync(email, password)
        );

    private Task<IdentityResult> Reset(string email, string password) =>
        WithScope(services =>
            services.GetRequiredService<AccountService>().ResetPasswordAsync(email, password)
        );

    private async Task<string> NewAccount()
    {
        var email = NewEmail();
        Assert.True((await Create(email)).Succeeded);
        return email;
    }

    private HttpClient NewClient()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");
        return client;
    }

    private static Task<HttpResponseMessage> SignIn(
        HttpClient client,
        string? email,
        string? password = Password
    ) => client.PostAsJsonAsync("/api/auth/sign-in", new { email, password });

    private static async Task<HttpStatusCode> Me(HttpClient client) =>
        (await client.GetAsync("/api/auth/me")).StatusCode;

    [Fact]
    public async Task Signing_in_identifies_the_user()
    {
        var email = await NewAccount();
        var client = NewClient();

        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(client, email)).StatusCode);

        var me = await client.GetFromJsonAsync<Dictionary<string, object>>("/api/auth/me");
        Assert.Equal(email, me!["email"].ToString());
    }

    [Fact]
    public async Task Sign_in_ignores_email_case_and_surrounding_spaces()
    {
        var email = await NewAccount();

        var response = await SignIn(NewClient(), $" {email.ToUpperInvariant()} ");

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
            ["api/auth/password-link", "api/auth/set-password", "api/auth/sign-in", "api/health", "api/{**path}", "{*path:nonfile}"],
            open
        );
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_look_the_same()
    {
        var wrongPassword = await SignIn(NewClient(), await NewAccount(), "not the password");
        var unknownEmail = await SignIn(NewClient(), NewEmail());

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
        Assert.Equal(await Detail(wrongPassword), await Detail(unknownEmail));

        static async Task<string> Detail(HttpResponseMessage response) =>
            (await response.Content.ReadFromJsonAsync<Dictionary<string, object>>())!["detail"]
                .ToString()!;
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("someone@example.com", null)]
    public async Task Incomplete_sign_ins_are_rejected(string? email, string? password)
    {
        var response = await SignIn(NewClient(), email, password);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_for_a_while()
    {
        var email = await NewAccount();
        var client = NewClient();
        for (var i = 0; i < 4; i++)
        {
            await SignIn(client, email, "not the password");
        }
        Assert.False(await IsLockedOut());

        await SignIn(client, email, "not the password");

        Assert.True(await IsLockedOut());
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(client, email)).StatusCode);

        // Pretend the 15 minutes have passed.
        await WithScope(async services =>
        {
            var users = services.GetRequiredService<UserManager<AppUser>>();
            var user = await users.FindByEmailAsync(email);
            Assert.InRange(
                user!.LockoutEnd!.Value - DateTimeOffset.UtcNow,
                TimeSpan.FromMinutes(14),
                TimeSpan.FromMinutes(15)
            );
            return await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddSeconds(-1));
        });
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(client, email)).StatusCode);

        Task<bool> IsLockedOut() =>
            WithScope(async services =>
            {
                var users = services.GetRequiredService<UserManager<AppUser>>();
                return await users.IsLockedOutAsync((await users.FindByEmailAsync(email))!);
            });
    }

    [Fact]
    public async Task Changes_without_the_custom_header_are_rejected()
    {
        var email = await NewAccount();
        var signedIn = NewClient();
        await SignIn(signedIn, email);
        signedIn.DefaultRequestHeaders.Remove(ForgedRequestProtection.HeaderName);

        var signOut = await signedIn.PostAsync("/api/auth/sign-out", null);
        var signIn = await SignIn(factory.CreateClient(), email);

        Assert.Equal(HttpStatusCode.Forbidden, signOut.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, signIn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await Me(signedIn));
    }

    [Fact]
    public async Task Resetting_a_password_replaces_it_and_ends_existing_sessions()
    {
        var email = await NewAccount();
        var client = NewClient();
        await SignIn(client, email);

        Assert.True((await Reset(email, NewPassword)).Succeeded);

        Assert.Equal(HttpStatusCode.Unauthorized, await Me(client));
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(client, email)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SignIn(client, email, NewPassword)).StatusCode
        );
    }

    [Fact]
    public async Task Resetting_a_password_unlocks_the_account()
    {
        var email = await NewAccount();
        var client = NewClient();
        for (var i = 0; i < 5; i++)
        {
            await SignIn(client, email, "not the password");
        }

        await Reset(email, NewPassword);

        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SignIn(client, email, NewPassword)).StatusCode
        );
    }

    [Fact]
    public async Task Each_account_gets_its_own_collection()
    {
        var emails = new[] { await NewAccount(), await NewAccount() };

        var collections = await WithScope(services =>
            services
                .GetRequiredService<AppDbContext>()
                .Users.Where(user => emails.Contains(user.Email))
                .Select(user => user.Collection.Id)
                .ToListAsync()
        );

        Assert.Equal(2, collections.Distinct().Count());
    }

    [Fact]
    public async Task Accounts_need_a_new_valid_email_and_a_long_password()
    {
        var email = await NewAccount();

        Assert.False((await Create(email.ToUpperInvariant())).Succeeded);
        Assert.False((await Create("not an email")).Succeeded);
        Assert.False((await Create(NewEmail(), "too short")).Succeeded);
    }

    [Fact]
    public async Task Commands_create_accounts_and_reset_passwords()
    {
        var email = NewEmail();

        Assert.Equal(0, await Run(["create-account", email], Password, Password));
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(NewClient(), email)).StatusCode);

        Assert.Equal(0, await Run(["reset-password", email], NewPassword, NewPassword));
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await SignIn(NewClient(), email, NewPassword)).StatusCode
        );
    }

    [Fact]
    public async Task Commands_report_mistakes()
    {
        Assert.Equal(1, await Run(["create-account"]));
        Assert.Equal(1, await Run(["create-account", NewEmail()], Password, NewPassword));
        Assert.Equal(1, await Run(["create-account", NewEmail()], "too short", "too short"));
        Assert.Equal(1, await Run(["reset-password", NewEmail()], Password, Password));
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
