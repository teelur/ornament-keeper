namespace OrnamentKeeper.Api.Data;

/// <summary>One ornament. Without a series, it is a one-off.</summary>
public class Ornament
{
    public const int NameMaxLength = 200;
    public const int EditionNameMaxLength = 100;
    public const int ItemNumberMaxLength = 50;
    public const int OwnerMaxLength = 100;
    public const int NotesMaxLength = 4000;

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid CollectionId { get; init; }
    public required string Name { get; set; }
    public int? Year { get; set; }
    public Guid? SeriesId { get; set; }
    public Series? Series { get; set; }
    public int? NumberInSeries { get; set; }
    public bool IsSpecialEdition { get; set; }
    public string? EditionName { get; set; }
    public string? ItemNumber { get; set; }
    /// <summary>What she paid, in dollars.</summary>
    public decimal? Price { get; set; }
    /// <summary>Whose ornament it is, such as a grandchild's name.</summary>
    public string? Owner { get; set; }
    public string? Notes { get; set; }

    /// <summary>Names the files in photo storage. Changes whenever the photo does.</summary>
    public Guid? PhotoId { get; set; }
    public DateTimeOffset AddedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
