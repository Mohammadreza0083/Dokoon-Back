// TDD skeleton (E4): signatures only; ScoreCursorTests define the behavior.
namespace Dokoon.BuildingBlocks.Application.Paging;

/// <summary>
/// Keyset position for lists ordered by a number (rating, eta, fee, distance) instead of time. The
/// sort name is part of the cursor, so a cursor of one ordering cannot be replayed on another.
/// </summary>
public readonly record struct ScorePosition(string Sort, double Score, Guid Id);

/// <summary>Opaque, base64url, at most <see cref="CursorCodec.MaxLength"/> characters.</summary>
public static class ScoreCursorCodec
{
    /// <summary>Sort names are short ASCII words: [a-z_], 1..16 characters.</summary>
    public static string Encode(ScorePosition position) => throw new NotImplementedException();

    /// <summary>False for anything that is not a cursor of <paramref name="expectedSort"/> (tampered, other sort, NaN).</summary>
    public static bool TryDecode(string? cursor, string expectedSort, out ScorePosition position) => throw new NotImplementedException();
}
