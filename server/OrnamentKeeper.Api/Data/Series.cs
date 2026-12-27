namespace OrnamentKeeper.Api.Data;

public class Series
{
    public const int NameMaxLength = 200;

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CollectionId { get; init; }
    public required string Name { get; init; }

    /// <summary>Stops the same series being added twice with different capital letters.</summary>
    public required string NormalizedName { get; init; }

    public List<Ornament> Ornaments { get; } = [];

    public static string Normalize(string name) => name.ToUpperInvariant();
}
