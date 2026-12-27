namespace OrnamentKeeper.Api.Data;

/// <summary>Owns ornaments. Accounts belong to a collection, so one can be shared later.</summary>
public class Collection
{
    public Guid Id { get; init; } = Guid.NewGuid();
}
