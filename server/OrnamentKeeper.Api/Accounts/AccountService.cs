using Microsoft.AspNetCore.Identity;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Accounts;

public class AccountService(UserManager<AppUser> userManager)
{
    /// <summary>Creates an account with its own empty collection.</summary>
    public Task<IdentityResult> CreateAsync(string email, string password) =>
        userManager.CreateAsync(
            new AppUser
            {
                UserName = email,
                Email = email,
                Collection = new Collection(),
            },
            password
        );

    /// <summary>Sets a new password, unlocks the account, and ends its existing sessions.</summary>
    public async Task<IdentityResult> ResetPasswordAsync(string email, string password)
    {
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            return IdentityResult.Failed(
                new IdentityError { Description = $"No account uses '{email}'." }
            );
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, password);
        if (!result.Succeeded)
        {
            return result;
        }

        await userManager.ResetAccessFailedCountAsync(user);
        return await userManager.SetLockoutEndDateAsync(user, null);
    }
}
