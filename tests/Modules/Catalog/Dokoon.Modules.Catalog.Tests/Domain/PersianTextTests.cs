using Dokoon.Modules.Catalog.Domain.Text;

namespace Dokoon.Modules.Catalog.Tests.Domain;

/// <summary>E4 T2: the one normal form used for names, search and suggestions. Persian test data is escaped.</summary>
public sealed class PersianTextTests
{
    // "pizza" written in Persian letters, with a Persian yeh: \u067E\u06CC\u062A\u0632\u0627
    private const string Pitza = "\u067E\u06CC\u062A\u0632\u0627";

    [Theory]
    [InlineData("\u064A", "\u06CC")] // Arabic yeh -> Persian yeh
    [InlineData("\u0649", "\u06CC")] // alef maksura -> Persian yeh
    [InlineData("\u0643", "\u06A9")] // Arabic kaf -> keheh
    [InlineData("\u0629", "\u0647")] // teh marbuta -> heh
    [InlineData("\u0623", "\u0627")] // alef with hamza above -> alef
    [InlineData("\u0625", "\u0627")] // alef with hamza below -> alef
    public void Arabic_letter_forms_become_persian(string input, string expected)
        => PersianText.Normalize(input).ShouldBe(expected);

    [Fact]
    public void A_name_typed_with_an_arabic_keyboard_matches_the_persian_one()
        => PersianText.Normalize("\u067E\u064A\u062A\u0632\u0627").ShouldBe(PersianText.Normalize(Pitza));

    [Fact]
    public void Diacritics_and_tatweel_are_removed()
        => PersianText.Normalize("\u067E\u0640\u06CC\u064E\u062A\u0632\u0651\u0627\u064B").ShouldBe(Pitza);

    [Fact]
    public void A_zero_width_non_joiner_becomes_a_space()
        => PersianText.Normalize("\u0645\u06CC\u200C\u062E\u0648\u0627\u0645").ShouldBe("\u0645\u06CC \u062E\u0648\u0627\u0645");

    [Theory]
    [InlineData("\u06F1\u06F2\u06F3", "123")] // Persian digits
    [InlineData("\u0661\u0662\u0663", "123")] // Arabic-Indic digits
    public void Digits_become_ascii(string input, string expected)
        => PersianText.Normalize(input).ShouldBe(expected);

    [Fact]
    public void Latin_is_lower_cased_and_spaces_are_collapsed_and_trimmed()
        => PersianText.Normalize("  Pizza \t  HUT\n ").ShouldBe("pizza hut");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u200C\u0640")]
    public void Nothing_left_is_an_empty_string(string? input)
        => PersianText.Normalize(input).ShouldBe(string.Empty);

    [Fact]
    public void Normalizing_twice_changes_nothing()
    {
        var once = PersianText.Normalize("  \u0643\u0628\u0627\u0628\u200C\u064A  KOOBIDEH \u06F2 ");

        PersianText.Normalize(once).ShouldBe(once);
    }

    [Fact]
    public void Already_clean_persian_is_kept_as_it_is()
        => PersianText.Normalize("\u06A9\u0628\u0627\u0628 \u06A9\u0648\u0628\u06CC\u062F\u0647").ShouldBe("\u06A9\u0628\u0627\u0628 \u06A9\u0648\u0628\u06CC\u062F\u0647");
}
