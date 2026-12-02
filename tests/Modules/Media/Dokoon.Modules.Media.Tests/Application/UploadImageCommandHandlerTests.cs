using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Application.UploadImage;
using Dokoon.Modules.Media.Domain;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Media.Tests.Application;

public sealed class UploadImageCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Owner = Guid.CreateVersion7();
    private readonly IImageProcessor _images = Substitute.For<IImageProcessor>();
    private readonly IObjectStorage _storage = Substitute.For<IObjectStorage>();
    private readonly IUploadRepository _uploads = Substitute.For<IUploadRepository>();
    private readonly FakeTimeProvider _clock = new(Now);

    public UploadImageCommandHandlerTests()
    {
        _images.ReencodeAsync(Arg.Any<byte[]>(), Arg.Any<ImageFormat>(), Arg.Any<CancellationToken>())
            .Returns(call => ValueTask.FromResult<Result<ProcessedImage>>(new ProcessedImage([1, 2, 3], call.Arg<ImageFormat>(), 32, 24)));
        _storage.SignedGetUrl(Arg.Any<string>(), Arg.Any<TimeSpan>()).Returns(call => new Uri("https://cdn.test/" + call.Arg<string>() + "?sig=x"));
    }

    private ValueTask<Result<UploadedImage>> Upload(byte[] content, long? declared = null)
        => new UploadImageCommandHandler(_images, _storage, _uploads, _clock)
            .Handle(new UploadImageCommand(Owner, new MemoryStream(content), declared ?? content.Length), CancellationToken.None);

    [Fact]
    public async Task A_png_is_reencoded_stored_recorded_and_answered_with_a_short_lived_url()
    {
        var result = await Upload(Fixture.Bytes("small.png"));

        result.IsSuccess.ShouldBeTrue();
        await _images.Received(1).ReencodeAsync(Arg.Any<byte[]>(), ImageFormat.Png, Arg.Any<CancellationToken>());
        await _storage.Received(1).PutAsync(Arg.Is<string>(k => k.StartsWith("uploads/2026/12/") && k.EndsWith(".png")),
            Arg.Is<byte[]>(b => b.SequenceEqual(new byte[] { 1, 2, 3 })), "image/png", Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            _storage.PutAsync(Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
            _uploads.AddAsync(Arg.Any<Dokoon.Modules.Media.Domain.Upload>(), Arg.Any<CancellationToken>());
        });
        await _uploads.Received(1).AddAsync(Arg.Is<Dokoon.Modules.Media.Domain.Upload>(u =>
            u.OwnerId == Owner && u.Format == ImageFormat.Png && u.SizeBytes == 3 && u.Width == 32 && u.Height == 24
            && u.Id.ToString() == result.Value.Id), Arg.Any<CancellationToken>());
        _storage.Received(1).SignedGetUrl(Arg.Any<string>(), MediaPolicy.SignedUrlLifetime);
        result.Value.Url.ShouldStartWith("https://cdn.test/uploads/2026/12/");
    }

    [Fact]
    public async Task A_declared_size_over_the_limit_is_refused_before_reading()
    {
        var result = await Upload([0xFF, 0xD8, 0xFF], declared: MediaPolicy.MaxBytes + 1);

        result.Error.ShouldBe(MediaErrors.TooLarge);
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task A_stream_longer_than_declared_is_still_capped()
    {
        var huge = new byte[MediaPolicy.MaxBytes + 10];
        Fixture.Bytes("small.png").CopyTo(huge, 0);

        (await Upload(huge, declared: 100)).Error.ShouldBe(MediaErrors.TooLarge);
        await AssertNothingStoredAsync();
    }

    [Theory]
    [InlineData("small.gif")]
    [InlineData("not-an-image.jpg")]
    public async Task Other_types_are_refused_by_their_bytes(string file)
    {
        (await Upload(Fixture.Bytes(file))).Error.ShouldBe(MediaErrors.TypeNotAllowed);
        await _images.DidNotReceiveWithAnyArgs().ReencodeAsync(default!, default, default);
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task An_image_the_processor_cannot_read_is_refused()
    {
        _images.ReencodeAsync(Arg.Any<byte[]>(), Arg.Any<ImageFormat>(), Arg.Any<CancellationToken>())
            .Returns(ValueTask.FromResult<Result<ProcessedImage>>(MediaErrors.InvalidImage));

        (await Upload(Fixture.Bytes("truncated.jpg"))).Error.ShouldBe(MediaErrors.InvalidImage);
        await AssertNothingStoredAsync();
    }

    [Fact]
    public async Task An_empty_file_is_not_an_image()
        => (await Upload([])).Error.ShouldBe(MediaErrors.TypeNotAllowed);

    private async Task AssertNothingStoredAsync()
    {
        await _storage.DidNotReceiveWithAnyArgs().PutAsync(default!, default!, default!, default);
        await _uploads.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public void The_upload_holds_no_database_transaction_while_it_decodes_and_stores()
        => typeof(UploadImageCommand).IsAssignableTo(typeof(Dokoon.BuildingBlocks.Application.INonTransactionalCommand)).ShouldBeTrue();
}

public sealed class UploadImageCommandValidatorTests
{
    [Fact]
    public void An_owner_and_content_are_required()
    {
        var validator = new UploadImageCommandValidator();

        validator.Validate(new UploadImageCommand(Guid.CreateVersion7(), new MemoryStream([1]), 1)).IsValid.ShouldBeTrue();
        validator.Validate(new UploadImageCommand(Guid.Empty, new MemoryStream([1]), 1)).IsValid.ShouldBeFalse();
        validator.Validate(new UploadImageCommand(Guid.CreateVersion7(), Stream.Null, -1)).IsValid.ShouldBeFalse();
    }
}
