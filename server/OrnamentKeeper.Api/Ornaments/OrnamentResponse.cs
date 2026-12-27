using System.Linq.Expressions;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Ornaments;

public record SeriesSummary(Guid Id, string Name);

public record OrnamentResponse(
    Guid Id,
    string Name,
    int? Year,
    SeriesSummary? Series,
    int? NumberInSeries,
    bool IsSpecialEdition,
    string? EditionName,
    string? ItemNumber,
    decimal? Price,
    string? Owner,
    string? Notes,
    Guid? PhotoId,
    DateTimeOffset AddedAt,
    DateTimeOffset UpdatedAt
)
{
    public static readonly Expression<Func<Ornament, OrnamentResponse>> FromOrnament =
        ornament => new OrnamentResponse(
            ornament.Id,
            ornament.Name,
            ornament.Year,
            ornament.Series == null
                ? null
                : new SeriesSummary(ornament.Series.Id, ornament.Series.Name),
            ornament.NumberInSeries,
            ornament.IsSpecialEdition,
            ornament.EditionName,
            ornament.ItemNumber,
            ornament.Price,
            ornament.Owner,
            ornament.Notes,
            ornament.PhotoId,
            ornament.AddedAt,
            ornament.UpdatedAt
        );
}

public record OrnamentPage(IReadOnlyList<OrnamentResponse> Items, int Total, int Page, int PageSize);
