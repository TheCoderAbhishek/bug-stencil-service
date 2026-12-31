using BugStencil.Application.Abstractions;
using BugStencil.Application.Errors;
using SkiaSharp;

namespace BugStencil.Infrastructure.Imaging;

/// <summary>
/// Checks signature, format and dimensions before decoding, then writes a new image. Only pixels survive, so
/// metadata such as location, and anything hidden after the image data, is dropped.
/// </summary>
internal sealed class SkiaImageProcessor : IImageProcessor
{
    public const int MaxBytes = 5 * 1024 * 1024;
    public const long MaxPixels = 12_000_000;
    private const int JpegQuality = 88;

    /// <summary>A decoded image can use 48 MB, so limit how many are open at once.</summary>
    private const int MaxParallel = 4;

    private static readonly SemaphoreSlim Slots = new(MaxParallel);

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];

    public async Task<ProcessedImage> ProcessAsync(byte[] upload, CancellationToken cancellationToken)
    {
        if (upload.Length > MaxBytes)
        {
            throw ScreenshotRejectedException.TooLarge();
        }

        var format = DetectFormat(upload) ?? throw ScreenshotRejectedException.UnsupportedType();

        await Slots.WaitAsync(cancellationToken);
        try
        {
            return await Task.Run(() => Reencode(upload, format), cancellationToken);
        }
        finally
        {
            Slots.Release();
        }
    }

    private static SKEncodedImageFormat? DetectFormat(ReadOnlySpan<byte> upload) =>
        upload.StartsWith(PngSignature) ? SKEncodedImageFormat.Png
        : upload.StartsWith(JpegSignature) ? SKEncodedImageFormat.Jpeg
        : null;

    private static ProcessedImage Reencode(byte[] upload, SKEncodedImageFormat expected)
    {
        using var data = SKData.CreateCopy(upload);
        using var codec = SKCodec.Create(data) ?? throw ScreenshotRejectedException.Unreadable();
        if (codec.EncodedFormat != expected)
        {
            throw ScreenshotRejectedException.UnsupportedType();
        }

        // The size comes from the header, so an oversized image is refused before memory is used for it.
        if ((long)codec.Info.Width * codec.Info.Height > MaxPixels)
        {
            throw ScreenshotRejectedException.DimensionsTooLarge();
        }

        using var srgb = SKColorSpace.CreateSrgb();
        var info = new SKImageInfo(
            codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888,
            expected == SKEncodedImageFormat.Jpeg ? SKAlphaType.Opaque : SKAlphaType.Unpremul, srgb);

        using var decoded = new SKBitmap(info);

        // Anything but Success, including "incomplete input", means the file is damaged.
        if (codec.GetPixels(info, decoded.GetPixels()) != SKCodecResult.Success)
        {
            throw ScreenshotRejectedException.Unreadable();
        }

        var upright = ApplyOrientation(decoded, codec.EncodedOrigin);
        try
        {
            using var encoded = upright.Encode(expected, JpegQuality)
                ?? throw ScreenshotRejectedException.Unreadable();
            if (encoded.Size > MaxBytes)
            {
                throw ScreenshotRejectedException.TooLarge();
            }

            return expected == SKEncodedImageFormat.Png
                ? new ProcessedImage(encoded.ToArray(), "image/png", ".png")
                : new ProcessedImage(encoded.ToArray(), "image/jpeg", ".jpg");
        }
        finally
        {
            if (!ReferenceEquals(upright, decoded))
            {
                upright.Dispose();
            }
        }
    }

    /// <summary>
    /// Phone photos often store their rotation as metadata. That is about to be removed, so turn the pixels instead.
    /// </summary>
    private static SKBitmap ApplyOrientation(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
        {
            return source;
        }

        float w = source.Width;
        float h = source.Height;
        var matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => SKMatrix.Identity,
        };

        var swapsSides = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var target = new SKBitmap(source.Info.WithSize(
            swapsSides ? source.Height : source.Width, swapsSides ? source.Width : source.Height)
            .WithAlphaType(SKAlphaType.Premul));

        using var canvas = new SKCanvas(target);
        canvas.Clear(SKColors.Transparent);
        canvas.SetMatrix(matrix);
        canvas.DrawBitmap(source, 0, 0, SKSamplingOptions.Default);
        return target;
    }
}
