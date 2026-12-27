using System.Text;
using ImageMagick;

namespace OrnamentKeeper.Api.Photos;

public record ProcessedPhoto(byte[] Full, byte[] Thumbnail);

/// <summary>Turns an uploaded photo into two WebP images that every browser can show.</summary>
public class PhotoProcessor
{
    private const uint FullSize = 2048;
    private const uint ThumbnailSize = 640;
    private const long MaxPixels = 100_000_000;

    // Large photos need a lot of memory for a moment, so they take turns.
    private readonly SemaphoreSlim _turn = new(1);

    static PhotoProcessor()
    {
        // Stops a small file that unpacks into something enormous.
        ResourceLimits.Memory = 1024 * 1024 * 1024;
        ResourceLimits.Disk = 0;
    }

    /// <summary>Returns null when the file is not a photo this app can read.</summary>
    public async Task<ProcessedPhoto?> ProcessAsync(byte[] file, CancellationToken cancellationToken)
    {
        if (DetectFormat(file) is not { } format)
        {
            return null;
        }

        await _turn.WaitAsync(cancellationToken);
        try
        {
            return await Task.Run(() => Process(file, format), cancellationToken);
        }
        catch (MagickException)
        {
            return null;
        }
        finally
        {
            _turn.Release();
        }
    }

    private static ProcessedPhoto? Process(byte[] file, MagickFormat format)
    {
        // iPhones can store several images in one file. The first is the photo.
        var settings = new MagickReadSettings
        {
            Format = format,
            FrameIndex = 0,
            FrameCount = 1,
        };

        var info = new MagickImageInfo(file, settings);
        if ((long)info.Width * info.Height > MaxPixels)
        {
            return null;
        }

        using var image = new MagickImage(file, settings);
        image.AutoOrient();
        // iPhone colors are wider than what most screens assume. Convert before dropping the profile.
        image.TransformColorSpace(ColorProfiles.SRGB);
        // Removes everything besides the picture, including where it was taken.
        image.Strip();

        var full = Shrink(image, FullSize);
        return new ProcessedPhoto(full, Shrink(image, ThumbnailSize));
    }

    private static byte[] Shrink(MagickImage image, uint size)
    {
        image.Resize(new MagickGeometry(size, size) { Greater = true });
        image.Quality = 80;
        return image.ToByteArray(MagickFormat.WebP);
    }

    /// <summary>
    /// Goes by the first bytes, not by what the browser claims. ImageMagick reads over a hundred
    /// formats, some of them risky, so it is always told which of these to use.
    /// </summary>
    private static MagickFormat? DetectFormat(ReadOnlySpan<byte> file)
    {
        if (file.Length < 12)
        {
            return null;
        }
        if (file.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return MagickFormat.Jpeg;
        }
        if (file.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']))
        {
            return MagickFormat.Png;
        }
        if (file.StartsWith("RIFF"u8) && file[8..].StartsWith("WEBP"u8))
        {
            return MagickFormat.WebP;
        }
        if (file[4..].StartsWith("ftyp"u8))
        {
            return Encoding.ASCII.GetString(file.Slice(8, 4)) switch
            {
                "heic" or "heix" or "heim" or "heis" or "mif1" or "msf1" => MagickFormat.Heic,
                "avif" => MagickFormat.Avif,
                _ => null,
            };
        }
        return null;
    }
}
