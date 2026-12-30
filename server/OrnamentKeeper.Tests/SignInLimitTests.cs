using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using OrnamentKeeper.Api.Accounts;

namespace OrnamentKeeper.Tests;

public class SignInLimitTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private HttpClient NewClient(WebApplicationFactory<Program> app, string address)
    {
        var client = app.CreateClient();
        client.DefaultRequestHeaders.Add(ForgedRequestProtection.HeaderName, "1");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", address);
        return client;
    }

    private static async Task<HttpStatusCode> TryToSignIn(HttpClient client) =>
        (
            await client.PostAsJsonAsync(
                "/api/auth/sign-in",
                new { username = $"{Guid.NewGuid():N}"[..20], password = "paper snowflake lane" }
            )
        ).StatusCode;

    private WebApplicationFactory<Program> LimitedApp(bool behindProxy)
    {
        var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("SignInLimit:Tries", "3");
            builder.UseSetting("SignInLimit:BehindProxy", behindProxy.ToString());
        });
        app.ClientOptions.BaseAddress = new Uri("https://localhost");
        return app;
    }

    [Fact]
    public async Task Without_a_proxy_a_made_up_address_does_not_give_more_tries()
    {
        using var limited = LimitedApp(behindProxy: false);
        for (var i = 1; i <= 3; i++)
        {
            var client = NewClient(limited, $"203.0.113.{i}");
            Assert.Equal(HttpStatusCode.Unauthorized, await TryToSignIn(client));
        }

        var another = NewClient(limited, "203.0.113.4");
        Assert.Equal(HttpStatusCode.TooManyRequests, await TryToSignIn(another));
    }

    [Theory]
    [InlineData("203.0.113.1", "203.0.113.1", "203.0.113.2")]
    [InlineData("2001:db8:1:1::1", "2001:db8:1:1::2", "2001:db8:1:2::1")]
    public async Task One_visitor_runs_out_of_tries_whatever_the_account(
        string address,
        string sameVisitor,
        string someoneElse
    )
    {
        using var limited = LimitedApp(behindProxy: true);
        var client = NewClient(limited, address);
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, await TryToSignIn(client));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await TryToSignIn(NewClient(limited, sameVisitor)));
        Assert.Equal(HttpStatusCode.Unauthorized, await TryToSignIn(NewClient(limited, someoneElse)));
        // The other ways in share the same count.
        foreach (var path in new[] { "sign-in/code", "password-link", "set-password" })
        {
            var response = await client.PostAsJsonAsync($"/api/auth/{path}", new { });
            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        }
    }
}
