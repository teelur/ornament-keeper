using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using OrnamentKeeper.Api.Data;
using OrnamentKeeper.Api.Ornaments;

namespace OrnamentKeeper.Api.Photos;

public static class PhotoEndpoints
{
    public const int MaxUploadBytes = 25 * 1024 * 1024;

    public static void MapPhotoEndpoints(this IEndpointRouteBuilder api)
    {
        api.MapPut("/ornaments/{id:guid}/photo", UploadAsync);
        api.MapDelete("/ornaments/{id:guid}/photo", RemoveAsync);
        api.MapGet(
            "/photos/{photoId:guid}/full",
            (Guid photoId, CurrentCollection collection, IPhotoStorage storage, HttpContext http) =>
                GetAsync(photoId, PhotoSize.Full, collection, storage, http)
        );
        api.MapGet(
            "/photos/{photoId:guid}/thumbnail",
            (Guid photoId, CurrentCollection collection, IPhotoStorage storage, HttpContext http) =>
                GetAsync(photoId, PhotoSize.Thumbnail, collection, storage, http)
        );
    }

    /// <summary>The body is the photo itself. Replaces the photo the ornament had.</summary>
    private static async Task<IResult> UploadAsync(
        Guid id,
        HttpContext http,
        CurrentCollection collection,
        PhotoProcessor processor,
        IPhotoStorage storage,
        ILogger<PhotoProcessor> logger
    )
    {
        var ornament = (await collection.GetOrnamentsAsync()).Where(o => o.Id == id);
        var before = await ornament.Select(o => new { o.PhotoId }).SingleOrDefaultAsync();
        if (before is null)
        {
            return Results.NotFound();
        }

        if (await ReadBodyAsync(http) is not { } file)
        {
            return Results.Problem(
                $"This photo is too large. Choose one under {MaxUploadBytes / 1024 / 1024} MB.",
                statusCode: StatusCodes.Status413PayloadTooLarge
            );
        }
        if (await processor.ProcessAsync(file, http.RequestAborted) is not { } photo)
        {
            return Results.Problem(
                "This file could not be read as a photo. Try a different one.",
                statusCode: StatusCodes.Status400BadRequest
            );
        }

        // Every upload gets a new ID, so a photo never changes and browsers can keep it.
        var photoId = Guid.NewGuid();
        var isSaved = false;
        try
        {
            await storage.SaveAsync(photoId, PhotoSize.Full, photo.Full);
            await storage.SaveAsync(photoId, PhotoSize.Thumbnail, photo.Thumbnail);
            // Changes nothing if the ornament was deleted or got another photo in the meantime.
            isSaved =
                await ornament
                    .Where(o => o.PhotoId == before.PhotoId)
                    .ExecuteUpdateAsync(set =>
                        set.SetProperty(o => o.PhotoId, photoId)
                            .SetProperty(o => o.UpdatedAt, DateTimeOffset.UtcNow)
                    ) == 1;
        }
        finally
        {
            storage.TryDelete(isSaved ? before.PhotoId : photoId, logger);
        }

        return isSaved
            ? Results.Ok(await ornament.Select(OrnamentResponse.FromOrnament).SingleOrDefaultAsync())
            : ChangedElsewhere();
    }

    private static IResult ChangedElsewhere() =>
        Results.Problem(
            "This ornament was just changed somewhere else. Please try again.",
            statusCode: StatusCodes.Status409Conflict
        );

    private static async Task<IResult> RemoveAsync(
        Guid id,
        CurrentCollection collection,
        IPhotoStorage storage,
        ILogger<PhotoProcessor> logger
    )
    {
        var ornament = (await collection.GetOrnamentsAsync()).Where(o => o.Id == id);
        var before = await ornament.Select(o => new { o.PhotoId }).SingleOrDefaultAsync();
        if (before is null)
        {
            return Results.NotFound();
        }

        var removed = await ornament
            .Where(o => o.PhotoId != null && o.PhotoId == before.PhotoId)
            .ExecuteUpdateAsync(set =>
                set.SetProperty(o => o.PhotoId, (Guid?)null)
                    .SetProperty(o => o.UpdatedAt, DateTimeOffset.UtcNow)
            );
        if (removed == 1)
        {
            storage.TryDelete(before.PhotoId, logger);
        }
        else if (await ornament.AnyAsync(o => o.PhotoId != null))
        {
            return ChangedElsewhere(); // It got another photo in the meantime.
        }
        return Results.NoContent();
    }

    private static async Task<IResult> GetAsync(
        Guid photoId,
        PhotoSize size,
        CurrentCollection collection,
        IPhotoStorage storage,
        HttpContext http
    )
    {
        var isAllowed = await (await collection.GetOrnamentsAsync()).AnyAsync(o =>
            o.PhotoId == photoId
        );
        if (!isAllowed || storage.Open(photoId, size) is not { } content)
        {
            return Results.NotFound();
        }

        // Browsers keep a copy, but ask before each use whether this person may still see it.
        http.Response.Headers.CacheControl = "private, no-cache";
        return Results.Stream(
            content,
            "image/webp",
            entityTag: new EntityTagHeaderValue($"\"{photoId:N}\"")
        );
    }

    /// <summary>
    /// Deletes files that nothing refers to anymore. A leftover file is harmless, so a problem here is
    /// logged and does not fail the request.
    /// </summary>
    public static void TryDelete(this IPhotoStorage storage, Guid? photoId, ILogger logger)
    {
        if (photoId is null)
        {
            return;
        }
        try
        {
            storage.Delete(photoId.Value);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Could not delete photo {PhotoId}", photoId);
        }
    }

    /// <summary>Returns null when the body is over the limit.</summary>
    private static async Task<byte[]?> ReadBodyAsync(HttpContext http)
    {
        if (http.Request.ContentLength > MaxUploadBytes)
        {
            return null;
        }
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = MaxUploadBytes;
        }
        try
        {
            using var body = new MemoryStream();
            await http.Request.Body.CopyToAsync(body, http.RequestAborted);
            return body.Length > MaxUploadBytes ? null : body.ToArray();
        }
        catch (BadHttpRequestException exception)
            when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return null;
        }
    }
}
