using System.Net;
using System.Net.Http.Json;
using System.Text;
using ImageMagick;
using OrnamentKeeper.Api.Ornaments;
using OrnamentKeeper.Api.Photos;

namespace OrnamentKeeper.Tests;

public class PhotoTests(ApiFactory factory) : IClassFixture<ApiFactory>, IAsyncLifetime
{
    /// <summary>Like an iPhone photo: HEIC, Display P3 colors, stored sideways, and with a location.</summary>
    private static readonly byte[] Heic = File.ReadAllBytes("Files/sideways-with-location.heic");

    private HttpClient _client = null!;
    private Guid _ornamentId;

    public async Task InitializeAsync()
    {
        _client = await factory.CreateSignedInClientAsync();
        var response = await _client.PostAsJsonAsync("/api/ornaments", new { name = "Frosty" });
        _ornamentId = (await response.Content.ReadFromJsonAsync<OrnamentResponse>())!.Id;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private Task<HttpResponseMessage> Upload(byte[] file, HttpClient? client = null) =>
        (client ?? _client).PutAsync(
            $"/api/ornaments/{_ornamentId}/photo",
            new ByteArrayContent(file)
        );

    private async Task<Guid> UploadPhoto(byte[] file)
    {
        var response = await Upload(file);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrnamentResponse>())!.PhotoId!.Value;
    }

    private async Task<Guid?> CurrentPhoto() =>
        (await _client.GetFromJsonAsync<OrnamentResponse>($"/api/ornaments/{_ornamentId}"))!.PhotoId;

    private int FilesFor(Guid photoId) =>
        Directory.GetFiles(factory.PhotoFolder, $"{photoId:N}*").Length;

    private static byte[] Picture(uint width, uint height, MagickFormat format)
    {
        using var image = new MagickImage(MagickColors.Green, width, height);
        return image.ToByteArray(format);
    }

    [Fact]
    public async Task An_iPhone_photo_is_turned_upright_and_loses_its_location()
    {
        using (var original = new MagickImage(Heic))
        {
            Assert.NotNull(original.GetExifProfile()?.GetValue(ExifTag.GPSLatitude));
        }

        var photoId = await UploadPhoto(Heic);

        foreach (var (size, width, height) in new[] { ("full", 1200u, 900u), ("thumbnail", 640u, 480u) })
        {
            var response = await _client.GetAsync($"/api/photos/{photoId}/{size}");
            Assert.Equal("image/webp", response.Content.Headers.ContentType!.MediaType);
            using var image = new MagickImage(await response.Content.ReadAsByteArrayAsync());
            Assert.Equal((width, height), (image.Width, image.Height));
            Assert.Empty(image.ProfileNames);

            // Red on the left, blue on the right.
            using var pixels = image.GetPixels();
            var left = pixels.GetPixel((int)width / 4, (int)height / 2).ToColor()!;
            var right = pixels.GetPixel((int)width * 3 / 4, (int)height / 2).ToColor()!;
            Assert.True(left.R > 200 && left.B < 80, $"Left was {left}");
            Assert.True(right.B > 200 && right.R < 80, $"Right was {right}");
        }
    }

    [Theory]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Png)]
    [InlineData(MagickFormat.WebP)]
    public async Task Large_photos_shrink_and_small_ones_keep_their_size(MagickFormat format)
    {
        var large = await UploadPhoto(Picture(3000, 1500, format));
        using var shrunk = new MagickImage(await _client.GetByteArrayAsync($"/api/photos/{large}/full"));
        Assert.Equal((2048u, 1024u), (shrunk.Width, shrunk.Height));

        var small = await UploadPhoto(Picture(300, 200, format));
        using var kept = new MagickImage(await _client.GetByteArrayAsync($"/api/photos/{small}/full"));
        Assert.Equal((300u, 200u), (kept.Width, kept.Height));
    }

    [Fact]
    public async Task Another_account_cannot_see_change_or_remove_a_photo()
    {
        var photoId = await UploadPhoto(Heic);
        var stranger = await factory.CreateSignedInClientAsync();

        HttpResponseMessage[] refused =
        [
            await stranger.GetAsync($"/api/photos/{photoId}/full"),
            await stranger.GetAsync($"/api/photos/{photoId}/thumbnail"),
            await Upload(Heic, stranger),
            await stranger.DeleteAsync($"/api/ornaments/{_ornamentId}/photo"),
        ];

        Assert.All(refused, response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        Assert.Equal(photoId, await CurrentPhoto());
        Assert.Equal(2, FilesFor(photoId));
    }

    [Fact]
    public async Task Photos_need_a_signed_in_user()
    {
        var photoId = await UploadPhoto(Heic);
        var response = await factory.CreateClient().GetAsync($"/api/photos/{photoId}/full");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Replacing_removing_and_deleting_clean_up_the_files()
    {
        var first = await UploadPhoto(Heic);
        var second = await UploadPhoto(Heic);
        Assert.Equal((0, 2), (FilesFor(first), FilesFor(second)));

        await _client.DeleteAsync($"/api/ornaments/{_ornamentId}/photo");
        Assert.Null(await CurrentPhoto());
        Assert.Equal(0, FilesFor(second));

        var third = await UploadPhoto(Heic);
        await _client.DeleteAsync($"/api/ornaments/{_ornamentId}");
        Assert.Equal(0, FilesFor(third));
        var response = await _client.GetAsync($"/api/photos/{third}/full");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Editing_the_other_fields_keeps_the_photo()
    {
        var photoId = await UploadPhoto(Heic);
        await _client.PutAsJsonAsync($"/api/ornaments/{_ornamentId}", new { name = "Renamed" });
        Assert.Equal(photoId, await CurrentPhoto());
    }

    public static TheoryData<string, byte[]> NotPhotos =>
        new()
        {
            { "empty", [] },
            { "text", Encoding.UTF8.GetBytes("This is just a line of text.") },
            { "svg", Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='9' height='9'/>") },
            { "broken jpeg", [0xFF, 0xD8, 0xFF, .. new byte[100]] },
            { "cut off heic", Heic[..600] },
            { "too many pixels", Picture(20_000, 6_000, MagickFormat.Png) },
        };

    [Theory]
    [MemberData(nameof(NotPhotos))]
    public async Task Other_files_are_refused_and_the_photo_stays(string kind, byte[] file)
    {
        var photoId = await UploadPhoto(Heic);
        var response = await Upload(file);
        Assert.True(HttpStatusCode.BadRequest == response.StatusCode, $"{kind}: {response.StatusCode}");
        Assert.Equal(photoId, await CurrentPhoto());
        Assert.Equal(2, FilesFor(photoId));
    }

    [Fact]
    public async Task Files_over_the_limit_are_refused()
    {
        var response = await Upload(new byte[PhotoEndpoints.MaxUploadBytes + 1]);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }
}
