using System.Text;
using BugStencil.Application.Errors;
using BugStencil.Infrastructure.Imaging;
using SkiaSharp;

namespace BugStencil.Infrastructure.Tests;

public class SkiaImageProcessorTests
{
    private readonly SkiaImageProcessor _processor = new();

    [Theory]
    [InlineData(SKEncodedImageFormat.Png, "image/png", ".png")]
    [InlineData(SKEncodedImageFormat.Jpeg, "image/jpeg", ".jpg")]
    public async Task Valid_image_keeps_its_format_and_size(SKEncodedImageFormat format, string type, string extension)
    {
        var result = await Process(Quadrants(60, 40).Encode(format, 95).ToArray());

        using var image = SKBitmap.Decode(result.Content);
        Assert.Equal((60, 40), (image.Width, image.Height));
        Assert.Equal((type, extension), (result.ContentType, result.Extension));
    }

    [Fact]
    public async Task Png_transparency_survives()
    {
        using var bitmap = new SKBitmap(10, 10, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        bitmap.Erase(new SKColor(200, 30, 60, 128));

        var result = await Process(bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray());

        using var image = SKBitmap.Decode(result.Content);
        Assert.Equal(128, image.GetPixel(5, 5).Alpha);
    }

    /// <summary>Builds the stored pixels from the EXIF definition, so the expected picture is always the same.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public async Task Photo_is_turned_upright_for_every_orientation(int orientation)
    {
        const int w = 64;
        const int h = 32;
        using var upright = Quadrants(w, h);
        var swaps = orientation >= 5;
        using var stored = new SKBitmap(swaps ? h : w, swaps ? w : h);
        for (var row = 0; row < stored.Height; row++)
        {
            for (var col = 0; col < stored.Width; col++)
            {
                var (x, y) = orientation switch
                {
                    1 => (col, row),
                    2 => (w - 1 - col, row),
                    3 => (w - 1 - col, h - 1 - row),
                    4 => (col, h - 1 - row),
                    5 => (row, col),
                    6 => (w - 1 - row, col),
                    7 => (w - 1 - row, h - 1 - col),
                    _ => (row, h - 1 - col),
                };
                stored.SetPixel(col, row, upright.GetPixel(x, y));
            }
        }

        var jpeg = WithExif(stored.Encode(SKEncodedImageFormat.Jpeg, 100).ToArray(), (byte)orientation, "note");
        var result = await Process(jpeg);

        using var image = SKBitmap.Decode(result.Content);
        Assert.Equal((w, h), (image.Width, image.Height));
        foreach (var (x, y) in new[] { (12, 8), (52, 8), (12, 24), (52, 24) })
        {
            AssertClose(upright.GetPixel(x, y), image.GetPixel(x, y));
        }
    }

    [Fact]
    public async Task Metadata_and_hidden_trailing_data_are_removed()
    {
        const string secret = "GPS 18.5204N 73.8567E";
        var jpeg = WithExif(Quadrants(40, 40).Encode(SKEncodedImageFormat.Jpeg, 90).ToArray(), 1, secret);
        byte[] png = [.. Quadrants(40, 40).Encode(SKEncodedImageFormat.Png, 100).ToArray(), .. "<script>alert(1)</script>"u8];
        Assert.Contains(secret, Encoding.Latin1.GetString(jpeg));

        Assert.DoesNotContain(secret, Encoding.Latin1.GetString((await Process(jpeg)).Content));
        Assert.DoesNotContain("script", Encoding.Latin1.GetString((await Process(png)).Content));
    }

    [Theory]
    [InlineData("<html><script>alert(1)</script></html>")]
    [InlineData("GIF89a-and-more-bytes")]
    [InlineData("")]
    public Task Other_file_types_are_refused(string content) =>
        ExpectRejection(Encoding.ASCII.GetBytes(content), ErrorCodes.ScreenshotTypeUnsupported);

    [Fact]
    public async Task Damaged_images_are_refused()
    {
        var png = Quadrants(200, 200).Encode(SKEncodedImageFormat.Png, 100).ToArray();
        var jpeg = Quadrants(200, 200).Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();

        await ExpectRejection([.. png.Take(8), .. new byte[100]], ErrorCodes.ScreenshotUnreadable);
        await ExpectRejection(png[..(png.Length / 2)], ErrorCodes.ScreenshotUnreadable);
        await ExpectRejection(jpeg[..(jpeg.Length / 2)], ErrorCodes.ScreenshotUnreadable);
    }

    [Fact]
    public async Task Twelve_megapixels_is_the_limit()
    {
        var atLimit = await Process(Solid(4000, 3000));
        Assert.NotEmpty(atLimit.Content);
        await ExpectRejection(Solid(4001, 3000), ErrorCodes.ScreenshotDimensionsTooLarge);
    }

    [Fact]
    public Task Upload_above_5_MiB_is_refused() =>
        ExpectRejection(new byte[SkiaImageProcessor.MaxBytes + 1], ErrorCodes.ScreenshotTooLarge);

    [Fact]
    public async Task Result_above_5_MiB_is_refused()
    {
        using var noise = new SKBitmap(3400, 3400, SKColorType.Rgba8888, SKAlphaType.Opaque);
        var pixels = new byte[noise.ByteCount];
        new Random(7).NextBytes(pixels);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, noise.GetPixels(), pixels.Length);

        // The largest upload that still fits. Saving it again at a higher quality pushes it over the limit.
        var small = new[] { 60, 50, 40, 30, 20 }
            .Select(quality => noise.Encode(SKEncodedImageFormat.Jpeg, quality).ToArray())
            .First(jpeg => jpeg.Length <= SkiaImageProcessor.MaxBytes);
        Assert.InRange(small.Length, 1, SkiaImageProcessor.MaxBytes);

        await ExpectRejection(small, ErrorCodes.ScreenshotTooLarge);
    }

    private Task<Application.Abstractions.ProcessedImage> Process(byte[] upload) =>
        _processor.ProcessAsync(upload, TestContext.Current.CancellationToken);

    private async Task ExpectRejection(byte[] upload, string code)
    {
        var error = await Assert.ThrowsAsync<ScreenshotRejectedException>(() => Process(upload));
        Assert.Equal(code, error.Code);
    }

    private static SKBitmap Quadrants(int width, int height)
    {
        var bitmap = new SKBitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, (x < width / 2, y < height / 2) switch
                {
                    (true, true) => SKColors.Red,
                    (false, true) => SKColors.Lime,
                    (true, false) => SKColors.Blue,
                    _ => SKColors.White,
                });
            }
        }

        return bitmap;
    }

    private static byte[] Solid(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SteelBlue);
        return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    /// <summary>Inserts an EXIF block with an orientation and a description after the JPEG start marker.</summary>
    private static byte[] WithExif(byte[] jpeg, byte orientation, string description)
    {
        var text = Encoding.ASCII.GetBytes(description + "\0");
        byte[] tiff =
        [
            .. "II*\0"u8, 8, 0, 0, 0,
            2, 0,
            0x0E, 0x01, 2, 0, (byte)text.Length, 0, 0, 0, 38, 0, 0, 0,
            0x12, 0x01, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0,
            0, 0, 0, 0,
            .. text,
        ];
        byte[] payload = [.. "Exif\0\0"u8, .. tiff];
        var length = payload.Length + 2;
        return [0xFF, 0xD8, 0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. payload, .. jpeg.Skip(2)];
    }

    private static void AssertClose(SKColor expected, SKColor actual)
    {
        Assert.InRange(actual.Red, expected.Red - 12, expected.Red + 12);
        Assert.InRange(actual.Green, expected.Green - 12, expected.Green + 12);
        Assert.InRange(actual.Blue, expected.Blue - 12, expected.Blue + 12);
    }
}
