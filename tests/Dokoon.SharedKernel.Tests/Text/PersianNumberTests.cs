using Dokoon.SharedKernel.Text;

namespace Dokoon.SharedKernel.Tests.Text;

public sealed class PersianNumberTests
{
    [Theory]
    [InlineData("\u06F0\u06F9\u06F1\u06F2", "0912")]
    [InlineData("\u0660\u0661\u0662\u0663\u0664\u0665\u0666\u0667\u0668\u0669", "0123456789")]
    [InlineData(" A-\u06F1 ", " A-1 ")]
    public void NormalizeDigits_preserves_other_characters(string input, string expected)
        => PersianText.NormalizeDigits(input).ShouldBe(expected);

    [Fact]
    public void FormatToman_uses_persian_digits_and_group_separator()
        => PersianText.FormatToman(1250000).ShouldBe("\u06F1\u066C\u06F2\u06F5\u06F0\u066C\u06F0\u06F0\u06F0");
}
