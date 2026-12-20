using System.Text.Json;

namespace Dokoon.RepoTests;

public sealed class PromotionsSeedTests
{
    [Fact]
    public void Development_seed_has_three_ascii_codes_and_two_campaigns()
    {
        var text = RepoFiles.Read("deploy/db/seed/promotions-dev.json");
        text.ShouldNotMatch(@"[\u0600-\u06FF]");
        using var document = JsonDocument.Parse(text);
        var codes = document.RootElement.GetProperty("promoCodes").EnumerateArray()
            .Select(code => code.GetProperty("code").GetString()!).ToArray();
        codes.ShouldBe(["WELCOME", "FIX30", "REST1"], ignoreOrder: true);
        codes.ShouldAllBe(code => System.Text.RegularExpressions.Regex.IsMatch(code, "^[A-Z0-9-]{3,20}$"));
        document.RootElement.GetProperty("campaigns").GetArrayLength().ShouldBe(2);
    }
}
