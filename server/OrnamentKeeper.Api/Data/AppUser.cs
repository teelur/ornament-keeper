using Microsoft.AspNetCore.Identity;

namespace OrnamentKeeper.Api.Data;

public class AppUser : IdentityUser<Guid>
{
    public AppUser() => Id = Guid.NewGuid();

    public Guid CollectionId { get; set; }
    public Collection Collection { get; set; } = null!;
}
