using System.Text.Json;

namespace Dokoon.RepoTests;

public sealed class ReviewsSeedTests
{
    [Fact]
    public void Development_seed_has_three_english_banned_terms()
    {
        var text = RepoFiles.Read("deploy/db/seed/reviews-dev.json");
        text.ShouldNotMatch(@"[\u0600-\u06FF]");
        using var document = JsonDocument.Parse(text);
        var terms = document.RootElement.GetProperty("bannedTerms").EnumerateArray()
            .Select(term => term.GetString()!).ToArray();
        terms.Length.ShouldBe(3);
        terms.ShouldAllBe(term => System.Text.RegularExpressions.Regex.IsMatch(term, "^[a-z ]+$"));
    }
}
