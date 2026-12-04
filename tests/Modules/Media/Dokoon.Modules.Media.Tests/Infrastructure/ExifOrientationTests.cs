using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SkiaSharp;

namespace Dokoon.Modules.Media.Tests.Infrastructure;

/// <summary>
/// E3 T6: every EXIF orientation (1-8), mirrored ones included, is applied to the pixels before EXIF is dropped.
/// The source is 64x32 with four coloured quadrants, so each transform puts a known colour in the top-left corner.
/// </summary>
public sealed class ExifOrientationTests
{
    private static readonly SkiaImageProcessor Processor = new();
    private static readonly SKColor Red = new(220, 30, 30), Blue = new(30, 30, 220), Green = new(30, 200, 30), Yellow = new(230, 220, 30);

    /// <summary>Top-left red, top-right blue, bottom-left green, bottom-right yellow.</summary>
    private static byte[] Quadrants()
    {
        using var bitmap = new SKBitmap(64, 32);
        using (var canvas = new SKCanvas(bitmap))
        {
            using var paint = new SKPaint();
            foreach (var (color, x, y) in new[] { (Red, 0, 0), (Blue, 32, 0), (Green, 0, 16), (Yellow, 32, 16) })
            {
                paint.Color = color;
                canvas.DrawRect(x, y, 32, 16, paint);
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Jpeg, 95).ToArray();
    }

    /// <summary>Inserts a minimal big-endian EXIF APP1 segment with one Orientation (0x0112) entry right after SOI.</summary>
    private static byte[] WithOrientation(byte[] jpeg, ushort orientation)
    {
        byte[] tiff =
        [
            (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08, // header, IFD0 at offset 8
            0x00, 0x01,                                               // one entry
            0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01,           // Orientation, SHORT, count 1
            (byte)(orientation >> 8), (byte)orientation, 0x00, 0x00,  // value
            0x00, 0x00, 0x00, 0x00,                                   // no next IFD
        ];
        byte[] exif = [.. "Exif\0\0"u8.ToArray(), .. tiff];
        var length = exif.Length + 2;
        byte[] app1 = [0xFF, 0xE1, (byte)(length >> 8), (byte)length, .. exif];
        return [.. jpeg[..2], .. app1, .. jpeg[2..]];
    }

    private static bool Near(SKColor actual, SKColor expected)
        => Math.Abs(actual.Red - expected.Red) < 50 && Math.Abs(actual.Green - expected.Green) < 50 && Math.Abs(actual.Blue - expected.Blue) < 50;

    [Theory]
    [InlineData(1, 64, 32, "red", "blue")]    // as stored
    [InlineData(2, 64, 32, "blue", "red")]    // mirrored left-right
    [InlineData(3, 64, 32, "yellow", "green")] // rotated 180
    [InlineData(4, 64, 32, "green", "yellow")] // mirrored top-bottom
    [InlineData(5, 32, 64, "red", "green")]   // transposed
    [InlineData(6, 32, 64, "green", "red")]   // rotated 90 clockwise
    [InlineData(7, 32, 64, "yellow", "blue")] // transversed
    [InlineData(8, 32, 64, "blue", "yellow")] // rotated 90 counter-clockwise
    public void Every_exif_orientation_is_applied_to_the_pixels(ushort orientation, int width, int height, string topLeft, string topRight)
    {
        var input = WithOrientation(Quadrants(), orientation);
        using (var codec = SKCodec.Create(new SKMemoryStream(input)))
        {
            ((int)codec.EncodedOrigin).ShouldBe(orientation, "the fixture must carry the orientation");
        }

        var output = Processor.Reencode(input, ImageFormat.Jpeg).Value;

        (output.Width, output.Height).ShouldBe((width, height));
        using var decoded = SKBitmap.Decode(output.Bytes);
        var colors = new Dictionary<string, SKColor> { ["red"] = Red, ["blue"] = Blue, ["green"] = Green, ["yellow"] = Yellow };
        Near(decoded.GetPixel(width / 4, height / 4), colors[topLeft]).ShouldBeTrue($"top-left should be {topLeft}");
        Near(decoded.GetPixel(width * 3 / 4, height / 4), colors[topRight]).ShouldBeTrue($"top-right should be {topRight}");
    }

    [Fact]
    public void Start_up_creates_the_bucket_and_schedules_the_orphan_cleanup()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Database:ConnectionString"] = "Host=localhost;Database=unused" })
            .Build();
        using var services = new ServiceCollection().AddLogging().AddSingleton(TimeProvider.System)
            .AddSingleton(Substitute.For<IObjectStorage>())
            .AddMediaInfrastructure(configuration)
            .BuildServiceProvider();

        var hosted = services.GetServices<IHostedService>().ToList();
        hosted.OfType<StorageBucketInitializer>().Count().ShouldBe(1);
        hosted.OfType<OrphanObjectCleanup>().Count().ShouldBe(1);
    }
}

/// <summary>E3 T6: the self-test the runtime image runs in CI.</summary>
public sealed class MediaSelfTestTests
{
    [Fact]
    public void The_media_self_test_passes_where_skia_loads()
    {
        using var output = new StringWriter();

        MediaSelfTest.Run(output).ShouldBe(0);
        output.ToString().ShouldContain("ok");
    }
}
