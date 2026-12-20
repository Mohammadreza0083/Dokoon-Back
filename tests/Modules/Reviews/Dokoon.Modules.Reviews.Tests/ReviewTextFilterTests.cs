using Dokoon.Modules.Reviews.Domain;

namespace Dokoon.Modules.Reviews.Tests;

public sealed class ReviewTextFilterTests
{
    [Theory]
    [InlineData("\u06F0\u06F9\u06F1\u06F2 \u06F3\u06F4\u06F5 \u06F6\u06F7\u06F8\u06F9")]
    [InlineData("0912-345-6789")]
    [InlineData("+98 912 345 6789")]
    [InlineData("1234\u202E\u200C5678")]
    public void Detects_phone_numbers(string text) => ReviewTextFilter.Inspect(text, []).Phone.ShouldBeTrue();

    [Theory]
    [InlineData("t . me/abc")]
    [InlineData("www\u066Bsite\u066Bir")]
    [InlineData("@dokoon_off")]
    [InlineData("https://example.test")]
    public void Detects_links(string text) => ReviewTextFilter.Inspect(text, []).Link.ShouldBeTrue();

    [Fact]
    public void Detects_banned_terms_with_inserted_spaces_and_joiners()
    {
        ReviewTextFilter.Inspect("ba\u200Cd term", ["badterm"]).BannedTerm.ShouldBeTrue();
        ReviewTextFilter.Inspect("bad term!", ["bad term"]).BannedTerm.ShouldBeTrue();
    }

    [Fact]
    public void Leaves_innocuous_text_unflagged()
    {
        ReviewTextFilter.Inspect("5 stars, 2 people", ["badterm"]).Any.ShouldBeFalse();
        ReviewTextFilter.Inspect(null, ["badterm"]).Any.ShouldBeFalse();
        ReviewTextNormalizer.Normalize("\u06A9").ShouldBe(ReviewTextNormalizer.Normalize("\u0643"));
    }
}
