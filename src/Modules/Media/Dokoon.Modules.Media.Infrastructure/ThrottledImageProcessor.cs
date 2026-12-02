using Dokoon.Modules.Media.Application.Abstractions;
using Dokoon.Modules.Media.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Infrastructure;

/// <summary>
/// Caps how many images are decoded at once, process-wide, so uploads cannot exhaust memory together.
/// Waiting is asynchronous (no thread-pool thread is blocked) and stops when the request is cancelled.
/// </summary>
public sealed class ThrottledImageProcessor(IImageProcessor inner, int maxConcurrent) : IImageProcessor, IDisposable
{
    private readonly SemaphoreSlim _slots = new(maxConcurrent, maxConcurrent);

    public async ValueTask<Result<ProcessedImage>> ReencodeAsync(byte[] input, ImageFormat format, CancellationToken ct)
    {
        await _slots.WaitAsync(ct);
        try
        {
            return await inner.ReencodeAsync(input, format, ct);
        }
        finally
        {
            _slots.Release();
        }
    }

    public void Dispose() => _slots.Dispose();
}
