using Microsoft.EntityFrameworkCore;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Ornaments;

public enum OrnamentSort
{
    Name,
    YearNewest,
    YearOldest,
    RecentlyAdded,
}

/// <summary>Search, filters, sorting, and paging, taken from the query string. Filters combine.</summary>
public record OrnamentQuery(
    string? Search,
    int? Year,
    Guid? SeriesId,
    bool OneOffsOnly = false,
    bool SpecialEditionsOnly = false,
    string Sort = nameof(OrnamentSort.Name),
    int Page = 1,
    int PageSize = 50
)
{
    private const int SearchMaxLength = 200;
    private const int MaxPage = 100_000;
    private const int MaxPageSize = 100;

    // Parsed here because ASP.NET only accepts the exact capitals, and clients send "yearNewest".
    private OrnamentSort? ParsedSort =>
        Enum.TryParse<OrnamentSort>(Sort, ignoreCase: true, out var sort) && Enum.IsDefined(sort)
            ? sort
            : null;

    public Dictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (Search?.Length > SearchMaxLength)
        {
            errors["search"] = [$"Use {SearchMaxLength} characters or fewer."];
        }
        if (ParsedSort is null)
        {
            errors["sort"] = ["Use name, yearNewest, yearOldest, or recentlyAdded."];
        }
        if (Page is < 1 or > MaxPage)
        {
            errors["page"] = [$"Use a page from 1 to {MaxPage}."];
        }
        if (PageSize is < 1 or > MaxPageSize)
        {
            errors["pageSize"] = [$"Use a page size from 1 to {MaxPageSize}."];
        }
        return errors;
    }

    public IQueryable<Ornament> Filter(IQueryable<Ornament> ornaments)
    {
        // Every word has to appear somewhere, so "frosty tube" finds a match in any order.
        var words = OrnamentInput.Clean(Search)?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        foreach (var word in words ?? [])
        {
            var pattern = $"%{EscapeLike(word)}%";
            ornaments = ornaments.Where(o =>
                EF.Functions.ILike(o.Name, pattern, @"\")
                || EF.Functions.ILike(o.Series!.Name, pattern, @"\")
                || EF.Functions.ILike(o.ItemNumber!, pattern, @"\")
            );
        }

        if (Year is not null)
        {
            ornaments = ornaments.Where(o => o.Year == Year);
        }
        if (SeriesId is not null)
        {
            ornaments = ornaments.Where(o => o.SeriesId == SeriesId);
        }
        if (OneOffsOnly)
        {
            ornaments = ornaments.Where(o => o.SeriesId == null);
        }
        if (SpecialEditionsOnly)
        {
            ornaments = ornaments.Where(o => o.IsSpecialEdition);
        }
        return ornaments;
    }

    public IQueryable<Ornament> SortAndPage(IQueryable<Ornament> ornaments)
    {
        // Ornaments without a year go last either way.
        var sorted = ParsedSort switch
        {
            OrnamentSort.YearNewest => ornaments
                .OrderBy(o => o.Year == null)
                .ThenByDescending(o => o.Year)
                .ThenBy(o => o.Name),
            OrnamentSort.YearOldest => ornaments
                .OrderBy(o => o.Year == null)
                .ThenBy(o => o.Year)
                .ThenBy(o => o.Name),
            OrnamentSort.RecentlyAdded => ornaments.OrderByDescending(o => o.AddedAt),
            _ => ornaments.OrderBy(o => o.Name).ThenBy(o => o.Year),
        };

        // The ID settles ties, so nothing repeats or goes missing between pages.
        return sorted.ThenBy(o => o.Id).Skip((Page - 1) * PageSize).Take(PageSize);
    }

    private static string EscapeLike(string text) =>
        text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
