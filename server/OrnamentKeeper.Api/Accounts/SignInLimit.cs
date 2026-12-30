using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;

namespace OrnamentKeeper.Api.Accounts;

/// <summary>
/// Limits how often one visitor can try to get in, whatever the account. The lockout protects each
/// account, but not against trying a common password on many of them.
/// </summary>
public static class SignInLimit
{
    public const string Policy = "sign-in";

    public static void AddSignInLimit(this WebApplicationBuilder builder)
    {
        // Behind a reverse proxy, every request comes from the proxy, which names the visitor in a
        // header. Only where there is one, since anyone who reaches the app directly can write that
        // header. compose.prod.yml turns this on.
        if (builder.Configuration.GetValue<bool>("SignInLimit:BehindProxy"))
        {
            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
                // The proxy's address changes, so any private one is believed.
                string[] networks = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7"];
                foreach (var network in networks)
                {
                    options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
                }
            });
        }

        builder.Services.AddRateLimiter(options =>
        {
            // Plenty for a household behind one address, mistakes included.
            var tries = builder.Configuration.GetValue("SignInLimit:Tries", 30);
            options.AddPolicy(
                Policy,
                context =>
                    RateLimitPartition.GetFixedWindowLimiter(
                        Visitor(context.Connection.RemoteIpAddress),
                        _ => new FixedWindowRateLimiterOptions
                        {
                            PermitLimit = tries,
                            Window = TimeSpan.FromMinutes(5),
                        }
                    )
            );
            options.OnRejected = async (context, _) =>
                await Results
                    .Problem(
                        "Too many tries. Wait a few minutes, then try again.",
                        statusCode: StatusCodes.Status429TooManyRequests
                    )
                    .ExecuteAsync(context.HttpContext);
        });
    }

    /// <summary>One person is often given a whole block of IPv6 addresses, so those count as one.</summary>
    private static string Visitor(IPAddress? address)
    {
        if (address is null)
        {
            return "unknown";
        }
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        return address.AddressFamily == AddressFamily.InterNetworkV6
            ? Convert.ToHexString(address.GetAddressBytes()[..8])
            : address.ToString();
    }
}
