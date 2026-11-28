using System.Buffers.Binary;
using System.Buffers.Text;
using FluentValidation;

namespace Dokoon.BuildingBlocks.Application.Paging;

public readonly record struct CursorPosition(DateTimeOffset SortKey, Guid Id);

public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor);

public sealed record PageRequest(string? Cursor, int Limit = 20);

/// <summary>Opaque keyset cursor: 8 bytes of UTC ticks and 16 bytes of id, base64url.</summary>
public static class CursorCodec
{
    public const int MaxLength = 128;
    private const int ByteLength = 24;
    private const int EncodedLength = 32;

    public static string Encode(CursorPosition position)
    {
        Span<byte> bytes = stackalloc byte[ByteLength];
        BinaryPrimitives.WriteInt64BigEndian(bytes, position.SortKey.UtcTicks);
        position.Id.TryWriteBytes(bytes[8..], bigEndian: true, out _);
        return Base64Url.EncodeToString(bytes);
    }

    public static bool TryDecode(string? cursor, out CursorPosition position)
    {
        position = default;
        if (cursor is not { Length: EncodedLength } || !Base64Url.IsValid(cursor, out var length) || length != ByteLength)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[ByteLength];
        Base64Url.DecodeFromChars(cursor, bytes);
        var ticks = BinaryPrimitives.ReadInt64BigEndian(bytes);
        if (ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
        {
            return false;
        }

        position = new CursorPosition(new DateTimeOffset(ticks, TimeSpan.Zero), new Guid(bytes[8..], bigEndian: true));
        return true;
    }
}

public sealed class PageRequestValidator : AbstractValidator<PageRequest>
{
    public const int MaxLimit = 50;

    public PageRequestValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, MaxLimit);
        RuleFor(x => x.Cursor).Must(c => CursorCodec.TryDecode(c, out _)).When(x => x.Cursor is not null)
            .WithMessage("The cursor is not valid.");
    }
}
