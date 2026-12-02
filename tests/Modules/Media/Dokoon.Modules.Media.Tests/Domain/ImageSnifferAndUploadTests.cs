using Dokoon.Modules.Media.Domain;

namespace Dokoon.Modules.Media.Tests.Domain;

public sealed class ImageSnifferTests
{
    [Theory]
    [InlineData("photo-with-gps.jpg", ImageFormat.Jpeg)]
    [InlineData("small.png", ImageFormat.Png)]
    [InlineData("small.webp", ImageFormat.Webp)]
    public void Real_images_are_recognized_by_their_bytes(string file, ImageFormat format)
        => ImageSniffer.Detect(Fixture.Bytes(file).AsSpan(0, ImageSniffer.HeaderLength)).ShouldBe(format);

    [Theory]
    [InlineData("small.gif")]
    [InlineData("not-an-image.jpg")]
    public void Anything_else_is_refused_whatever_its_name(string file)
        => ImageSniffer.Detect(Fixture.Bytes(file).AsSpan(0, Math.Min(ImageSniffer.HeaderLength, Fixture.Bytes(file).Length))).ShouldBeNull();

    [Fact]
    public void A_header_shorter_than_needed_is_refused()
        => ImageSniffer.Detect(new byte[] { 0xFF, 0xD8 }).ShouldBeNull();

    [Fact]
    public void A_riff_file_that_is_not_webp_is_refused()
        => ImageSniffer.Detect("RIFF\0\0\0\0WAVE"u8).ShouldBeNull();
}

public sealed class UploadTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_storage_key_comes_from_server_values_only()
    {
        var upload = Upload.Create(Guid.CreateVersion7(), ImageFormat.Webp, 1234, 32, 24, Now);

        upload.StorageKey.ShouldBe($"uploads/2026/12/{upload.Id}.webp");
        upload.CreatedAt.ShouldBe(Now);
        upload.Width.ShouldBe(32);
    }

    [Fact]
    public void An_upload_has_an_owner_a_size_and_dimensions()
    {
        Should.Throw<ArgumentException>(() => Upload.Create(Guid.Empty, ImageFormat.Png, 10, 1, 1, Now));
        Should.Throw<ArgumentOutOfRangeException>(() => Upload.Create(Guid.CreateVersion7(), ImageFormat.Png, 0, 1, 1, Now));
        Should.Throw<ArgumentOutOfRangeException>(() => Upload.Create(Guid.CreateVersion7(), ImageFormat.Png, 10, 0, 1, Now));
    }
}
