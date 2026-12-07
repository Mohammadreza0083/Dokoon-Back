using Dokoon.BuildingBlocks.Application.Paging;

namespace Dokoon.BuildingBlocks.Application.Tests;

/// <summary>E4 T2: the keyset cursor of number-ordered lists (GET /restaurants with sort).</summary>
public sealed class ScoreCursorTests
{
    private static readonly Guid Id = Guid.Parse("01930000-0000-7000-8000-000000000001");

    [Theory]
    [InlineData("rating", 4.75)]
    [InlineData("eta", 25)]
    [InlineData("fee", 0)]
    [InlineData("distance", 1234.5678)]
    [InlineData("recommended", -3.5)]
    public void A_cursor_round_trips(string sort, double score)
    {
        var cursor = ScoreCursorCodec.Encode(new ScorePosition(sort, score, Id));

        ScoreCursorCodec.TryDecode(cursor, sort, out var back).ShouldBeTrue();
        back.ShouldBe(new ScorePosition(sort, score, Id));
    }

    [Fact]
    public void A_cursor_is_url_safe_and_short()
    {
        var cursor = ScoreCursorCodec.Encode(new ScorePosition("distance", double.MaxValue, Id));

        cursor.Length.ShouldBeLessThanOrEqualTo(CursorCodec.MaxLength);
        cursor.ShouldMatch("^[A-Za-z0-9_-]+$");
    }

    [Fact]
    public void A_cursor_of_another_sort_is_refused()
    {
        var cursor = ScoreCursorCodec.Encode(new ScorePosition("rating", 4, Id));

        ScoreCursorCodec.TryDecode(cursor, "fee", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a cursor")]
    [InlineData("AAAA")]
    [InlineData("%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%")]
    public void Garbage_is_refused(string? cursor)
        => ScoreCursorCodec.TryDecode(cursor, "rating", out _).ShouldBeFalse();

    [Fact]
    public void A_cursor_longer_than_the_limit_is_refused()
        => ScoreCursorCodec.TryDecode(new string('A', CursorCodec.MaxLength + 1), "rating", out _).ShouldBeFalse();

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void A_score_that_is_not_a_finite_number_cannot_be_encoded(double score)
        => Should.Throw<ArgumentOutOfRangeException>(() => ScoreCursorCodec.Encode(new ScorePosition("rating", score, Id)));

    [Theory]
    [InlineData("")]
    [InlineData("Rating")]
    [InlineData("a-very-long-sort-name")]
    public void An_invalid_sort_name_cannot_be_encoded(string sort)
        => Should.Throw<ArgumentException>(() => ScoreCursorCodec.Encode(new ScorePosition(sort, 1, Id)));
}
