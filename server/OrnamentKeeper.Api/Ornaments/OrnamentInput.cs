using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Ornaments;

/// <summary>The fields a person fills in. Editing replaces all of them.</summary>
public record OrnamentInput(
    string? Name,
    int? Year,
    Guid? SeriesId,
    int? NumberInSeries,
    bool IsSpecialEdition,
    string? EditionName,
    string? ItemNumber,
    string? Notes,
    decimal? Price = null,
    string? Owner = null
)
{
    /// <summary>
    /// Chosen by the app when adding, so that sending the same ornament again does not add it twice.
    /// Ignored when editing.
    /// </summary>
    public Guid? Id { get; init; }

    /// <summary>Trims text, and treats blank text as missing.</summary>
    public OrnamentInput Clean() =>
        this with
        {
            Name = Clean(Name),
            EditionName = Clean(EditionName),
            ItemNumber = Clean(ItemNumber),
            Owner = Clean(Owner),
            Notes = Clean(Notes),
        };

    public static string? Clean(string? text)
    {
        // PostgreSQL cannot store null characters.
        text = text?.Replace("\0", "").Trim();
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>Problems by field name. Call this on cleaned input.</summary>
    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();

        if (Name is null)
        {
            errors["name"] = ["Enter a name."];
        }
        CheckLength("name", Name, Ornament.NameMaxLength);
        CheckLength("editionName", EditionName, Ornament.EditionNameMaxLength);
        CheckLength("itemNumber", ItemNumber, Ornament.ItemNumberMaxLength);
        CheckLength("owner", Owner, Ornament.OwnerMaxLength);
        CheckLength("notes", Notes, Ornament.NotesMaxLength);

        if (Price is < 0 or >= 1_000_000 || (Price is { } price && decimal.Round(price, 2) != price))
        {
            errors["price"] = ["Enter a price from 0 to 999,999.99, with no more than two decimals."];
        }

        if (Year is < 1000 or > 9999)
        {
            errors["year"] = ["Enter a four-digit year."];
        }
        if (NumberInSeries < 1)
        {
            errors["numberInSeries"] = ["Enter a number of 1 or more."];
        }

        if (SeriesId is null && NumberInSeries is not null)
        {
            errors["numberInSeries"] = ["Choose a series before adding a number."];
        }
        if (SeriesId is null && IsSpecialEdition)
        {
            errors["isSpecialEdition"] = ["Choose a series before marking a special edition."];
        }
        if (!IsSpecialEdition && EditionName is not null)
        {
            errors["editionName"] = ["Only special editions have an edition name."];
        }

        return errors;

        void CheckLength(string field, string? value, int max)
        {
            if (value?.Length > max)
            {
                errors[field] = [$"Use {max} characters or fewer."];
            }
        }
    }

    public void CopyTo(Ornament ornament)
    {
        ornament.Name = Name!;
        ornament.Year = Year;
        ornament.SeriesId = SeriesId;
        ornament.NumberInSeries = NumberInSeries;
        ornament.IsSpecialEdition = IsSpecialEdition;
        ornament.EditionName = EditionName;
        ornament.ItemNumber = ItemNumber;
        ornament.Price = Price;
        ornament.Owner = Owner;
        ornament.Notes = Notes;
    }
}
