using Microsoft.AspNetCore.Identity;

namespace OrnamentKeeper.Api.Accounts;

/// <summary>Commands for whoever runs the site, since there is no public sign-up.</summary>
public static class AccountCommands
{
    private const string Create = "create-account";
    private const string CreateAdmin = "create-admin";
    private const string Reset = "reset-password";
    private const string TurnOffTwoFactor = "turn-off-2fa";

    public static bool IsCommand(string[] args) => args is [Create or CreateAdmin or Reset or TurnOffTwoFactor, ..];

    /// <returns>The process exit code.</returns>
    public static async Task<int> RunAsync(
        string[] args,
        IServiceProvider services,
        Func<string, string?> askPassword,
        TextWriter output
    )
    {
        if (args is not [var command, var username])
        {
            await output.WriteLineAsync($"Usage: {args[0]} <username>");
            return 1;
        }

        if (command == TurnOffTwoFactor)
        {
            await using var turnOffScope = services.CreateAsyncScope();
            var found = await turnOffScope
                .ServiceProvider.GetRequiredService<AccountService>()
                .TurnOffTwoFactorAsync(username);
            await output.WriteLineAsync(
                found
                    ? $"Turned off two-step sign-in for {username}."
                    : $"No account uses '{username}'."
            );
            return found ? 0 : 1;
        }

        var password = askPassword("Password: ");
        if (string.IsNullOrEmpty(password) || password != askPassword("Repeat password: "))
        {
            await output.WriteLineAsync("The passwords are empty or do not match.");
            return 1;
        }

        await using var scope = services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        IdentityResult result =
            command == Reset
                ? await accounts.ResetPasswordAsync(username, password)
                : await accounts.CreateAsync(username, password, isAdmin: command == CreateAdmin);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                await output.WriteLineAsync(error.Description);
            }
            return 1;
        }

        await output.WriteLineAsync(
            command switch
            {
                Create => $"Created an account for {username}.",
                CreateAdmin => $"Created an admin account for {username}.",
                _ => $"Reset the password for {username}.",
            }
        );
        return 0;
    }

    /// <summary>Reads a password without showing it. Piped input is read one line at a time.</summary>
    public static string? AskPassword(string prompt)
    {
        if (Console.IsInputRedirected)
        {
            return Console.ReadLine();
        }

        Console.Write(prompt);
        var password = "";
        while (Console.ReadKey(intercept: true) is var key && key.Key != ConsoleKey.Enter)
        {
            if (key.Key == ConsoleKey.Backspace)
            {
                password = password.Length > 0 ? password[..^1] : password;
            }
            else if (!char.IsControl(key.KeyChar))
            {
                password += key.KeyChar;
            }
        }
        Console.WriteLine();
        return password;
    }
}
