using Dokoon.Modules.Media.Domain;
using SkiaSharp;

namespace Dokoon.Modules.Media.Infrastructure;

/// <summary>
/// E3 T6: "dotnet Dokoon.Api.dll --self-test-media" re-encodes a tiny built-in PNG and JPEG with the real processor
/// and exits 0, or prints the failure and exits 1. CI and pre-pr run it inside the runtime image, so a missing native
/// Skia library fails the build, not the first upload. Program.cs calls it before building the host.
/// </summary>
public static class MediaSelfTest
{
    public const string Switch = "--self-test-media";

    /// <returns>The process exit code.</returns>
    public static int Run(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        try
        {
            using var sample = new SKBitmap(new SKImageInfo(3, 2, SKColorType.Rgba8888, SKAlphaType.Opaque));
            sample.Erase(SKColors.CadetBlue);
            using var image = SKImage.FromBitmap(sample);
            var processor = new SkiaImageProcessor();

            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 85);
            if (png is null || jpeg is null ||
                processor.Reencode(png.ToArray(), ImageFormat.Png).IsFailure ||
                processor.Reencode(jpeg.ToArray(), ImageFormat.Jpeg).IsFailure)
            {
                output.WriteLine("media self-test failed");
                return 1;
            }

            output.WriteLine("media self-test ok");
            return 0;
        }
        catch (Exception error)
        {
            output.WriteLine($"media self-test failed ({error.GetType().Name})");
            return 1;
        }
    }
}
