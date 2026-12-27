namespace OrnamentKeeper.Api.Photos;

public enum PhotoSize
{
    Full,
    Thumbnail,
}

/// <summary>Where photos are kept. Small, so that files on disk can be swapped for object storage.</summary>
public interface IPhotoStorage
{
    Task SaveAsync(Guid photoId, PhotoSize size, byte[] content);

    /// <summary>Returns null when there is no such photo.</summary>
    Stream? Open(Guid photoId, PhotoSize size);

    void Delete(Guid photoId);
}

public class FilePhotoStorage : IPhotoStorage
{
    private readonly string _folder;

    public FilePhotoStorage(IConfiguration configuration)
    {
        _folder = Path.GetFullPath(
            configuration["Photos:Path"]
                ?? throw new InvalidOperationException("The folder 'Photos:Path' is not set.")
        );
        Directory.CreateDirectory(_folder);
    }

    private string PathTo(Guid photoId, PhotoSize size) =>
        Path.Combine(_folder, $"{photoId:N}-{size.ToString().ToLowerInvariant()}.webp");

    public Task SaveAsync(Guid photoId, PhotoSize size, byte[] content) =>
        File.WriteAllBytesAsync(PathTo(photoId, size), content);

    public Stream? Open(Guid photoId, PhotoSize size)
    {
        try
        {
            return File.OpenRead(PathTo(photoId, size));
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    public void Delete(Guid photoId)
    {
        foreach (var size in Enum.GetValues<PhotoSize>())
        {
            File.Delete(PathTo(photoId, size));
        }
    }
}
