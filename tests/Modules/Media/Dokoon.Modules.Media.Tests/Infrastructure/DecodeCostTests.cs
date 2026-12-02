using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Domain;
using Dokoon.Modules.Media.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Dokoon.Modules.Media.Tests.Infrastructure;

/// <summary>
/// One upload must not cost hundreds of MB: a highly compressible 5 MB file can declare tens of megapixels.
/// Large images are decoded near their final size, and only a few decodes run at once.
/// </summary>
public sealed class DecodeCostTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_large_image_is_decoded_at_the_smallest_supported_scale_that_still_covers_the_maximum_edge()
    {
        // A codec that supports eighths, like libjpeg.
        static SKSizeI Eighths(float scale)
        {
            var k = Math.Clamp((int)Math.Ceiling(scale * 8), 1, 8);
            return new SKSizeI(6000 * k / 8, 4000 * k / 8);
        }

        SkiaImageProcessor.DecodeSize(new SKSizeI(6000, 4000), Eighths).ShouldBe(new SKSizeI(2250, 1500));
    }

    [Fact]
    public void An_image_within_the_maximum_edge_is_decoded_at_full_size()
        => SkiaImageProcessor.DecodeSize(new SKSizeI(1200, 800), _ => throw new InvalidOperationException("not asked"))
            .ShouldBe(new SKSizeI(1200, 800));

    [Fact]
    public void A_codec_that_only_offers_smaller_sizes_decodes_at_full_size()
        => SkiaImageProcessor.DecodeSize(new SKSizeI(3000, 1500), _ => new SKSizeI(1500, 750)).ShouldBe(new SKSizeI(3000, 1500));

    [Fact]
    public void A_cheap_low_entropy_image_of_many_megapixels_is_processed_to_the_maximum_edge()
    {
        using var bitmap = new SKBitmap(6000, 6000);
        bitmap.Erase(SKColors.Gray);
        using var image = SKImage.FromBitmap(bitmap);
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 80);
        jpeg.Size.ShouldBeLessThan(MediaPolicy.MaxBytes, "the attack image fits in an allowed upload");

        var output = new SkiaImageProcessor().Reencode(jpeg.ToArray(), ImageFormat.Jpeg).Value;

        (output.Width, output.Height).ShouldBe((MediaPolicy.MaxEdge, MediaPolicy.MaxEdge));
    }

    [Fact]
    public async Task Only_a_few_images_are_decoded_at_the_same_time()
    {
        var inner = new SlowProcessor();
        var throttled = new ThrottledImageProcessor(inner, maxConcurrent: 2);

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
            (await throttled.ReencodeAsync([1], ImageFormat.Png, Ct)).IsSuccess.ShouldBeTrue(), Ct)));

        inner.Calls.ShouldBe(8);
        inner.MostAtOnce.ShouldBe(2);
    }

    [Fact]
    public async Task A_cancelled_request_stops_waiting_for_a_decode_slot()
    {
        var gate = new ManualResetEventSlim();
        var throttled = new ThrottledImageProcessor(new SlowProcessor(gate), maxConcurrent: 1);
        var busy = Task.Run(async () => await throttled.ReencodeAsync([1], ImageFormat.Png, Ct), Ct);
        await Task.Delay(50, Ct);

        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Should.ThrowAsync<OperationCanceledException>(async () => await throttled.ReencodeAsync([1], ImageFormat.Png, cancel.Token));

        gate.Set();
        (await busy).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void The_application_gets_the_throttled_processor()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Database:ConnectionString"] = "Host=localhost;Database=unused" })
            .Build();
        using var services = new ServiceCollection()
            .AddMediaInfrastructure(configuration)
            .BuildServiceProvider();

        services.GetRequiredService<IImageProcessor>()
            .ShouldBeOfType<ThrottledImageProcessor>();
    }

    private sealed class SlowProcessor(ManualResetEventSlim? gate = null) : IImageProcessor
    {
        private int _now;
        private int _most;
        private int _calls;

        public int MostAtOnce => _most;
        public int Calls => _calls;

        public ValueTask<Result<ProcessedImage>> ReencodeAsync(byte[] input, ImageFormat format, CancellationToken ct)
        {
            Interlocked.Increment(ref _calls);
            var now = Interlocked.Increment(ref _now);
            int seen;
            while (now > (seen = _most) && Interlocked.CompareExchange(ref _most, now, seen) != seen)
            {
            }

            if (gate is null) Thread.Sleep(40); else gate.Wait(TimeSpan.FromSeconds(5), ct);
            Interlocked.Decrement(ref _now);
            return ValueTask.FromResult<Result<ProcessedImage>>(new ProcessedImage([1], format, 1, 1));
        }
    }
}
