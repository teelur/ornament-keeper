using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Accounts;

/// <summary>
/// One-time links for choosing a password, for new accounts and forgotten passwords. An account has
/// at most one, so making a new link cancels the old one.
/// </summary>
public class PasswordLinks(AppDbContext db, AccountService accounts)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <returns>The secret part of the link, or null when there is no such account.</returns>
    public async Task<string?> CreateAsync(Guid userId)
    {
        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var expiresAt = DateTimeOffset.UtcNow + Lifetime;
        var updated = await db
            .Users.Where(user => user.Id == userId)
            .ExecuteUpdateAsync(set =>
                set.SetProperty(user => user.PasswordLinkHash, Hash(token))
                    .SetProperty(user => user.PasswordLinkExpiresAt, expiresAt)
                    // Makes a password change that is under way with the old link fail.
                    .SetProperty(user => user.ConcurrencyStamp, Guid.NewGuid().ToString())
            );
        return updated == 1 ? token : null;
    }

    /// <summary>Returns null when the link is unknown, used, replaced, or expired.</summary>
    public async Task<AppUser?> FindUserAsync(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }
        var hash = Hash(token);
        var now = DateTimeOffset.UtcNow;
        return await db.Users.SingleOrDefaultAsync(user =>
            user.PasswordLinkHash == hash && user.PasswordLinkExpiresAt > now
        );
    }

    /// <summary>Sets the password and uses up the link. A refused password leaves the link working.</summary>
    public async Task<IdentityResult> UseAsync(AppUser user, string password)
    {
        // Saved together with the new password, so the link can only work once.
        user.PasswordLinkHash = null;
        user.PasswordLinkExpiresAt = null;
        return await accounts.ResetPasswordAsync(user, password);
    }

    /// <summary>
    /// Only this is stored, so a copy of the database does not give anyone working links. The token is
    /// long and random, so it needs no slow password hash.
    /// </summary>
    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
