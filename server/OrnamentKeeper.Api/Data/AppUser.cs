using Microsoft.AspNetCore.Identity;

namespace OrnamentKeeper.Api.Data;

public class AppUser : IdentityUser<Guid>
{
    public AppUser() => Id = Guid.NewGuid();

    /// <summary>Admins can manage accounts, but cannot see other people's ornaments.</summary>
    public bool IsAdmin { get; init; }

    /// <summary>See PasswordLinks.</summary>
    public string? PasswordLinkHash { get; set; }
    public DateTimeOffset? PasswordLinkExpiresAt { get; set; }

    public Guid CollectionId { get; set; }
    public Collection Collection { get; set; } = null!;
}
