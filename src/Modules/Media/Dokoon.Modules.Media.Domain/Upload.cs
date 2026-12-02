using Dokoon.SharedKernel;

namespace Dokoon.Modules.Media.Domain;

/// <summary>A stored, re-encoded image owned by the person who uploaded it.</summary>
public sealed class Upload : AggregateRoot<Guid>
{
    private Upload() { }

    public Guid OwnerId { get; private set; }
    public ImageFormat Format { get; private set; }

    /// <summary>uploads/{yyyy}/{MM}/{id}.{ext}: built from server values only, never from user input.</summary>
    public string StorageKey { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Throws for an empty owner, a non-positive size or non-positive dimensions.</summary>
    public static Upload Create(Guid ownerId, ImageFormat format, long sizeBytes, int width, int height, DateTimeOffset now)
        => throw new NotImplementedException();
}
