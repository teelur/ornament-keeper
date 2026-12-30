using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Accounts;

public static class AccountSetup
{
    public static void AddAccounts(this WebApplicationBuilder builder)
    {
        var services = builder.Services;

        services
            .AddDataProtection()
            .SetApplicationName("OrnamentKeeper")
            .PersistKeysToDbContext<AppDbContext>();

        services
            .AddIdentityCore<AppUser>(options =>
            {
                // AccountService checks new usernames. An email address is optional.
                options.User.AllowedUserNameCharacters = "";

                // Length matters more than symbols, and a few plain words are easier to remember.
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;

                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddSignInManager()
            .AddDefaultTokenProviders();

        // How soon a password reset ends sessions that are already signed in.
        services.Configure<SecurityStampValidatorOptions>(options =>
            options.ValidationInterval = TimeSpan.FromMinutes(1)
        );

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.AddAuthorization();
        void Protect(CookieBuilder cookie, string name)
        {
            cookie.Name = name;
            cookie.HttpOnly = true;
            cookie.SameSite = SameSiteMode.Strict;
            // The Vite dev server uses plain HTTP, which some browsers refuse for secure cookies.
            cookie.SecurePolicy = builder.Environment.IsDevelopment()
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
        }

        // Remembers for a few minutes whose password was right, until their code arrives.
        services.Configure<CookieAuthenticationOptions>(
            IdentityConstants.TwoFactorUserIdScheme,
            options => Protect(options.Cookie, "ornament-keeper-code")
        );
        services.ConfigureApplicationCookie(options =>
        {
            Protect(options.Cookie, "ornament-keeper");
            options.ExpireTimeSpan = TimeSpan.FromDays(90);
            options.SlidingExpiration = true;

            // This is an API, so answer with a status code instead of redirecting to a page.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        services.AddScoped<AccountService>();
        services.AddScoped<PasswordLinks>();
    }
}
