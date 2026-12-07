using System.Buffers.Binary;
using System.Buffers.Text;
using System.Text;

namespace Dokoon.BuildingBlocks.Application.Paging;

/// <summary>
/// Keyset position for lists ordered by a number (rating, eta, fee, distance) instead of time. The
/// sort name is part of the cursor, so a cursor of one ordering cannot be replayed on another.
/// </summary>
public readonly record struct ScorePosition(string Sort, double Score, Guid Id);

/// <summary>Opaque, base64url, at most <see cref="CursorCodec.MaxLength"/> characters.</summary>
public static class ScoreCursorCodec
{
    private const int PositionLength = sizeof(double) + 16;
    private const int MaxSortLength = 16;

    /// <summary>Sort names are short ASCII words: [a-z_], 1..16 characters.</summary>
    public static string Encode(ScorePosition position)
    {
        if (!IsSort(position.Sort))
        {
            throw new ArgumentException("The sort name is invalid.", nameof(position));
        }

        if (!double.IsFinite(position.Score))
        {
            throw new ArgumentOutOfRangeException(nameof(position), "The score must be finite.");
        }

        Span<byte> bytes = stackalloc byte[PositionLength + position.Sort.Length];
        BinaryPrimitives.WriteDoubleBigEndian(bytes, position.Score);
        position.Id.TryWriteBytes(bytes[sizeof(double)..PositionLength], bigEndian: true, out _);
        Encoding.ASCII.GetBytes(position.Sort.AsSpan(), bytes[PositionLength..]);
        return Base64Url.EncodeToString(bytes);
    }

    /// <summary>False for anything that is not a cursor of <paramref name="expectedSort"/> (tampered, other sort, NaN).</summary>
    public static bool TryDecode(string? cursor, string expectedSort, out ScorePosition position)
    {
        position = default;
        if (!IsSort(expectedSort) || cursor is not { Length: > 0 and <= CursorCodec.MaxLength }
            || !Base64Url.IsValid(cursor, out var length) || length != PositionLength + expectedSort.Length)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[length];
        Base64Url.DecodeFromChars(cursor, bytes);
        var score = BinaryPrimitives.ReadDoubleBigEndian(bytes);
        if (!double.IsFinite(score) || !string.Equals(Encoding.ASCII.GetString(bytes[PositionLength..]), expectedSort, StringComparison.Ordinal))
        {
            return false;
        }

        position = new ScorePosition(expectedSort, score, new Guid(bytes[sizeof(double)..PositionLength], bigEndian: true));
        return true;
    }

    private static bool IsSort(string? sort)
        => sort is { Length: > 0 and <= MaxSortLength } && sort.All(c => c is >= 'a' and <= 'z' or '_');
}
