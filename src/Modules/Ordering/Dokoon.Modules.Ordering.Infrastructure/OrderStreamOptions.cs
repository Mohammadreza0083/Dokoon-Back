namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>Section "Ordering": the accept window and the stream ticket lifetime.</summary>
public sealed class OrderStreamOptions
{
    public const int DefaultTicketTtlSeconds = 30;

    public int StreamTicketTtlSeconds { get; set; } = DefaultTicketTtlSeconds;
}
