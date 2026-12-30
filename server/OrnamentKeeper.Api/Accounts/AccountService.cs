using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OrnamentKeeper.Api.Data;
using OrnamentKeeper.Api.Photos;

namespace OrnamentKeeper.Api.Accounts;

public enum DeleteAccountResult
{
    Deleted,
    NotFound,
    LastAdmin,
}

public partial class AccountService(
    UserManager<AppUser> userManager,
    AppDbContext db,
    IPhotoStorage photos,
    ILogger<AccountService> logger
)
{
    private static readonly IdentityError InvalidUsername = new()
    {
        Code = nameof(IdentityErrorDescriber.InvalidUserName),
        Description =
            "Use 3 to 30 letters, numbers, dots, dashes or underscores. Start with a letter or number.",
    };

    /// <summary>
    /// Never allows an @, so a username cannot be mistaken for an email address if people can sign in
    /// with either one day.
    /// </summary>
    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{2,29}\z")]
    private static partial Regex UsernameRule();

    /// <summary>
    /// Creates an account with its own empty collection. Without a password, nobody can sign in to it
    /// until they choose one through a link.
    /// </summary>
    public Task<IdentityResult> CreateAsync(string username, string? password, bool isAdmin = false)
    {
        if (!UsernameRule().IsMatch(username))
        {
            return Task.FromResult(IdentityResult.Failed(InvalidUsername));
        }

        var user = new AppUser
        {
            UserName = username,
            IsAdmin = isAdmin,
            Collection = new Collection(),
        };
        return password is null
            ? userManager.CreateAsync(user)
            : userManager.CreateAsync(user, password);
    }

    /// <summary>
    /// Sets a new password, unlocks the account, and ends its existing sessions. Also cancels its
    /// one-time link.
    /// </summary>
    public async Task<IdentityResult> ResetPasswordAsync(string username, string password) =>
        await userManager.FindByNameAsync(username) is { } user
            ? await ResetPasswordAsync(user, password)
            : IdentityResult.Failed(
                new IdentityError { Description = $"No account uses '{username}'." }
            );

    public async Task<IdentityResult> ResetPasswordAsync(AppUser user, string password)
    {
        // Saved together with the new password, so a link can only work once.
        user.PasswordLinkHash = null;
        user.PasswordLinkExpiresAt = null;

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var result = await userManager.ResetPasswordAsync(user, token, password);
        if (!result.Succeeded)
        {
            return result;
        }

        await userManager.ResetAccessFailedCountAsync(user);
        return await userManager.SetLockoutEndDateAsync(user, null);
    }

    /// <summary>
    /// For someone turning it off, or who lost their authenticator app and recovery codes. Forgets
    /// the secret, and ends the account's sessions.
    /// </summary>
    public async Task TurnOffTwoFactorAsync(AppUser user)
    {
        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user);
    }

    public async Task<bool> TurnOffTwoFactorAsync(string username)
    {
        if (await userManager.FindByNameAsync(username) is not { } user)
        {
            return false;
        }
        await TurnOffTwoFactorAsync(user);
        return true;
    }

    /// <summary>
    /// Deletes an account and its collection, with every ornament and photo. A collection that
    /// someone else also uses stays.
    /// </summary>
    public async Task<DeleteAccountResult> DeleteAsync(Guid userId)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        // Locks the admins, so that two of them cannot remove each other at the same time.
        var adminIds = await db
            .Database.SqlQuery<Guid>(
                $"""SELECT "Id" AS "Value" FROM "AspNetUsers" WHERE "IsAdmin" ORDER BY "Id" FOR UPDATE"""
            )
            .ToListAsync();
        if (adminIds is [var lastAdmin] && lastAdmin == userId)
        {
            return DeleteAccountResult.LastAdmin;
        }

        var collectionId = await db
            .Users.Where(user => user.Id == userId)
            .Select(user => user.CollectionId)
            .SingleOrDefaultAsync();
        if (await db.Users.Where(user => user.Id == userId).ExecuteDeleteAsync() == 0)
        {
            return DeleteAccountResult.NotFound;
        }

        List<Guid?> photoIds = [];
        if (!await db.Users.AnyAsync(user => user.CollectionId == collectionId))
        {
            var ornaments = db.Ornaments.Where(ornament => ornament.CollectionId == collectionId);
            photoIds = await ornaments
                .Where(ornament => ornament.PhotoId != null)
                .Select(ornament => ornament.PhotoId)
                .ToListAsync();
            await ornaments.ExecuteDeleteAsync();
            await db.Series.Where(s => s.CollectionId == collectionId).ExecuteDeleteAsync();
            await db.Collections.Where(c => c.Id == collectionId).ExecuteDeleteAsync();
        }
        await transaction.CommitAsync();

        // Only once the deletion is certain, since files cannot be brought back.
        foreach (var photoId in photoIds)
        {
            photos.TryDelete(photoId, logger);
        }
        return DeleteAccountResult.Deleted;
    }
}
