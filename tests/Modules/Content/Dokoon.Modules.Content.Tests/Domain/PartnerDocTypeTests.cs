using Dokoon.Modules.Content.Domain;

namespace Dokoon.Modules.Content.Tests.Domain;

public sealed class PartnerDocTypeTests
{
    [Fact]
    public void Key_is_stable_and_stage_defaults_to_registration()
    {
        var doc = DocType.Create(PartnerAudience.Restaurant, "Business license", null, true, ["image/jpeg"], 5, 0, "business-license");

        doc.Key.ShouldBe("business-license");
        doc.Stage.ShouldBe(DocTypeStage.Registration);
    }

    [Fact]
    public void Later_is_preserved()
        => DocType.Create(PartnerAudience.Restaurant, "Health permit", null, false, ["image/png"], 5, 0, "health-permit", DocTypeStage.Later)
            .Stage.ShouldBe(DocTypeStage.Later);

    [Theory]
    [InlineData("x", "image/jpeg", 5)]
    [InlineData("BusinessLicense", "image/jpeg", 5)]
    [InlineData("business_license", "image/jpeg", 5)]
    [InlineData("business-license", "application/pdf", 5)]
    [InlineData("business-license", "image/jpeg", 6)]
    public void Invalid_key_format_or_size_is_rejected(string key, string mimeType, int maxMb)
        => Should.Throw<ArgumentException>(() => DocType.Create(PartnerAudience.Restaurant, "Business license", null, true, [mimeType], maxMb, 0, key));
}
