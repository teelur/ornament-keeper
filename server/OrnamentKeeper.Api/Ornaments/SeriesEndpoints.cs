using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrnamentKeeper.Api.Data;

namespace OrnamentKeeper.Api.Ornaments;

public static class SeriesEndpoints
{
    private record SeriesInput(string? Name);

    private record SeriesResponse(Guid Id, string Name, int OrnamentCount);

    public static void MapSeriesEndpoints(this IEndpointRouteBuilder api)
    {
        var series = api.MapGroup("/series");
        series.MapGet("/", ListAsync);
        series.MapPost("/", AddAsync);
    }

    private static async Task<List<SeriesResponse>> ListAsync(CurrentCollection collection) =>
        await (await collection.GetSeriesAsync())
            .OrderBy(series => series.Name)
            .Select(series => new SeriesResponse(series.Id, series.Name, series.Ornaments.Count))
            .ToListAsync();

    /// <summary>Adds a series, or returns the one that already has this name.</summary>
    private static async Task<IResult> AddAsync(
        SeriesInput input,
        CurrentCollection collection,
        AppDbContext db
    )
    {
        var name = OrnamentInput.Clean(input.Name);
        if (name is null || name.Length > Series.NameMaxLength)
        {
            return Results.ValidationProblem(
                new Dictionary<string, string[]>
                {
                    ["name"] =
                    [
                        name is null
                            ? "Enter a name."
                            : $"Use {Series.NameMaxLength} characters or fewer.",
                    ],
                }
            );
        }

        var normalizedName = Series.Normalize(name);
        if (await FindAsync() is { } existing)
        {
            return Results.Ok(existing);
        }

        var series = new Series
        {
            CollectionId = await collection.GetIdAsync(),
            Name = name,
            NormalizedName = normalizedName,
        };
        db.Series.Add(series);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException exception)
            when (exception.InnerException
                    is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            )
        {
            // Another request added the same name a moment ago.
            return Results.Ok(await FindAsync());
        }
        return Results.Created((string?)null, new SeriesResponse(series.Id, series.Name, 0));

        async Task<SeriesResponse?> FindAsync() =>
            await (await collection.GetSeriesAsync())
                .Where(s => s.NormalizedName == normalizedName)
                .Select(s => new SeriesResponse(s.Id, s.Name, s.Ornaments.Count))
                .SingleOrDefaultAsync();
    }
}
