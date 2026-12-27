using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrnamentKeeper.Api.Data;
using OrnamentKeeper.Api.Photos;

namespace OrnamentKeeper.Api.Ornaments;

public static class OrnamentEndpoints
{
    public static void MapOrnamentEndpoints(this IEndpointRouteBuilder api)
    {
        var ornaments = api.MapGroup("/ornaments");
        ornaments.MapGet("/", ListAsync);
        ornaments.MapGet("/years", ListYearsAsync);
        ornaments.MapGet("/owners", ListOwnersAsync);
        ornaments.MapPost("/", AddAsync);
        ornaments.MapGet("/{id:guid}", GetAsync);
        ornaments.MapPut("/{id:guid}", EditAsync);
        ornaments.MapDelete("/{id:guid}", DeleteAsync);
    }

    private static async Task<IResult> ListAsync(
        [AsParameters] OrnamentQuery query,
        CurrentCollection collection
    )
    {
        var errors = query.Validate();
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var matches = query.Filter(await collection.GetOrnamentsAsync());
        var total = await matches.CountAsync();
        var items = await query
            .SortAndPage(matches)
            .Select(OrnamentResponse.FromOrnament)
            .ToListAsync();
        return Results.Ok(new OrnamentPage(items, total, query.Page, query.PageSize));
    }

    /// <summary>The years to offer in the year filter, newest first.</summary>
    private static async Task<List<int>> ListYearsAsync(CurrentCollection collection) =>
        await (await collection.GetOrnamentsAsync())
            .Where(ornament => ornament.Year != null)
            .Select(ornament => ornament.Year!.Value)
            .Distinct()
            .OrderDescending()
            .ToListAsync();

    /// <summary>The owners already used. Names that differ only in capitals count as one.</summary>
    private static async Task<List<string>> ListOwnersAsync(CurrentCollection collection) =>
        await KnownOwnersAsync(collection);

    private static async Task<List<string>> KnownOwnersAsync(CurrentCollection collection) =>
        (
            await (await collection.GetOrnamentsAsync())
                .Where(ornament => ornament.Owner != null)
                .Select(ornament => ornament.Owner!)
                .Distinct()
                .ToListAsync()
        )
            .GroupBy(owner => owner, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Key)
            .OrderBy(owner => owner, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Uses the spelling an owner already has, so that one person is not split across spellings.</summary>
    private static async Task<OrnamentInput> UseKnownOwnerAsync(
        OrnamentInput input,
        CurrentCollection collection
    )
    {
        if (input.Owner is null)
        {
            return input;
        }
        var known = (await KnownOwnersAsync(collection)).FirstOrDefault(owner =>
            string.Equals(owner, input.Owner, StringComparison.OrdinalIgnoreCase)
        );
        return known is null ? input : input with { Owner = known };
    }

    /// <summary>Adds an ornament, or updates it when an earlier try already added it.</summary>
    private static async Task<IResult> AddAsync(
        OrnamentInput input,
        CurrentCollection collection,
        AppDbContext db
    )
    {
        input = await UseKnownOwnerAsync(input.Clean(), collection);
        var errors = await ValidateAsync(input, collection);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var id = input.Id ?? Guid.NewGuid();
        var ornament = new Ornament
        {
            Id = id,
            CollectionId = await collection.GetIdAsync(),
            Name = input.Name!,
        };
        input.CopyTo(ornament);
        db.Ornaments.Add(ornament);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException exception)
            when (exception.InnerException
                    is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
            )
        {
            db.ChangeTracker.Clear();
            return await EditAsync(id, input, collection, db);
        }

        return Results.Created($"/api/ornaments/{id}", await FindAsync(id, collection));
    }

    private static async Task<IResult> GetAsync(Guid id, CurrentCollection collection) =>
        await FindAsync(id, collection) is { } ornament ? Results.Ok(ornament) : Results.NotFound();

    private static async Task<IResult> EditAsync(
        Guid id,
        OrnamentInput input,
        CurrentCollection collection,
        AppDbContext db
    )
    {
        var ornament = await (await collection.GetOrnamentsAsync()).SingleOrDefaultAsync(o =>
            o.Id == id
        );
        if (ornament is null)
        {
            return Results.NotFound();
        }

        input = await UseKnownOwnerAsync(input.Clean(), collection);
        var errors = await ValidateAsync(input, collection);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        input.CopyTo(ornament);
        ornament.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return Results.Ok(await FindAsync(id, collection));
    }

    private static async Task<IResult> DeleteAsync(
        Guid id,
        CurrentCollection collection,
        IPhotoStorage photos,
        ILogger<PhotoProcessor> logger
    )
    {
        var ornament = (await collection.GetOrnamentsAsync()).Where(o => o.Id == id);
        var photoId = await ornament.Select(o => o.PhotoId).SingleOrDefaultAsync();
        if (await ornament.ExecuteDeleteAsync() == 0)
        {
            return Results.NotFound();
        }
        photos.TryDelete(photoId, logger);
        return Results.NoContent();
    }

    private static async Task<OrnamentResponse?> FindAsync(Guid id, CurrentCollection collection) =>
        await (await collection.GetOrnamentsAsync())
            .Where(ornament => ornament.Id == id)
            .Select(OrnamentResponse.FromOrnament)
            .SingleOrDefaultAsync();

    private static async Task<Dictionary<string, string[]>> ValidateAsync(
        OrnamentInput input,
        CurrentCollection collection
    )
    {
        var errors = input.Validate();
        if (
            input.SeriesId is { } seriesId
            && !await (await collection.GetSeriesAsync()).AnyAsync(series => series.Id == seriesId)
        )
        {
            errors["seriesId"] = ["This series does not exist."];
        }
        return errors;
    }
}
