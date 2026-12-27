using Microsoft.AspNetCore.Identity;

namespace OrnamentKeeper.Api.Data;

public class AppUser : IdentityUser<Guid>
{
    public AppUser() => Id = Guid.NewGuid();

    /// <summary>Admins can manage accounts, but cannot see other people's ornaments.</summary>
    public bool IsAdmin { get; init; }

    public Guid CollectionId { get; set; }
    public Collection Collection { get; set; } = null!;
}
