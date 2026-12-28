using System.Globalization;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Domain;

/// <summary>A stored, re-encoded image owned by the person who uploaded it.</summary>
public sealed class Upload : AggregateRoot<Guid>
{
    private Upload() { }

    public bool ForTicket { get; private set; }
    public bool ForBanner { get; private set; }
    public Guid OwnerId { get; private set; }
    public ImageFormat Format { get; private set; }

    /// <summary>uploads/{yyyy}/{MM}/{id}.{ext}: built from server values only, never from user input.</summary>
    public string StorageKey { get; private set; } = string.Empty;
    public string? PublicImageKey { get; private set; }

    public long SizeBytes { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Throws for an empty owner, a non-positive size or non-positive dimensions.</summary>
    public static Upload Create(Guid ownerId, ImageFormat format, long sizeBytes, int width, int height, DateTimeOffset now,
        bool forTicket = false, bool forBanner = false)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("An upload has an owner.", nameof(ownerId));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        var id = Ids.New();
        var utc = now.ToUniversalTime();
        return new Upload
        {
            Id = id,
            OwnerId = ownerId,
            ForTicket = forTicket,
            ForBanner = forBanner,
            Format = format,
            StorageKey = string.Create(CultureInfo.InvariantCulture, $"uploads/{utc.Year:D4}/{utc.Month:D2}/{id}.{format.Extension()}"),
            SizeBytes = sizeBytes,
            Width = width,
            Height = height,
            CreatedAt = now,
        };
    }
}
