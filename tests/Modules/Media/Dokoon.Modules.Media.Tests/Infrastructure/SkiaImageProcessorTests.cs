using System.Text;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure;

namespace Dokoon.Modules.Media.Tests.Infrastructure;

public sealed class SkiaImageProcessorTests
{
    private static readonly SkiaImageProcessor Processor = new();

    private static bool Contains(byte[] haystack, string text) => haystack.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0;

    [Fact]
    public void Exif_and_gps_do_not_survive_reencoding()
    {
        var input = Fixture.Bytes("photo-with-gps.jpg");
        Contains(input, "Exif").ShouldBeTrue("the fixture must carry EXIF");
        Contains(input, "SyntheticCam").ShouldBeTrue();

        var output = Processor.Reencode(input, ImageFormat.Jpeg).Value;

        Contains(output.Bytes, "Exif").ShouldBeFalse();
        Contains(output.Bytes, "SyntheticCam").ShouldBeFalse();
        Contains(output.Bytes, "secret-description").ShouldBeFalse();
        output.Format.ShouldBe(ImageFormat.Jpeg);
        (output.Width, output.Height).ShouldBe((64, 48));
        ImageSniffer.Detect(output.Bytes).ShouldBe(ImageFormat.Jpeg);
    }

    [Theory]
    [InlineData("small.png", ImageFormat.Png)]
    [InlineData("small.webp", ImageFormat.Webp)]
    public void The_format_is_kept(string file, ImageFormat format)
    {
        var output = Processor.Reencode(Fixture.Bytes(file), format).Value;

        output.Format.ShouldBe(format);
        ImageSniffer.Detect(output.Bytes).ShouldBe(format);
        (output.Width, output.Height).ShouldBe((32, 24));
    }

    [Fact]
    public void A_large_image_is_scaled_to_the_maximum_edge_keeping_its_ratio()
    {
        var output = Processor.Reencode(Fixture.Bytes("wide.jpg"), ImageFormat.Jpeg).Value;

        output.Width.ShouldBe(MediaPolicy.MaxEdge);
        output.Height.ShouldBe(1024);
    }

    [Fact]
    public void A_pixel_bomb_is_refused_without_decoding()
        => Processor.Reencode(Fixture.Bytes("pixel-bomb.png"), ImageFormat.Png).Error.ShouldBe(MediaErrors.InvalidImage);

    [Fact]
    public void A_truncated_image_is_refused()
        => Processor.Reencode(Fixture.Bytes("truncated.jpg"), ImageFormat.Jpeg).Error.ShouldBe(MediaErrors.InvalidImage);

    [Fact]
    public void Bytes_that_do_not_match_the_format_are_refused()
        => Processor.Reencode(Fixture.Bytes("small.png"), ImageFormat.Jpeg).Error.ShouldBe(MediaErrors.InvalidImage);
}
