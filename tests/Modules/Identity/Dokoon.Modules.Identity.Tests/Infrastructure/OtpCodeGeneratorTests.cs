using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Otp;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

public sealed class OtpCodeGeneratorTests
{
    [Fact]
    public void Random_codes_are_ascii_digits_of_the_policy_length()
    {
        var generator = new RandomOtpCodeGenerator();
        for (var i = 0; i < 500; i++)
        {
            var code = generator.Next();
            code.Length.ShouldBe(OtpPolicy.CodeLength);
            code.ShouldAllBe(c => c >= '0' && c <= '9');
        }
    }

    [Fact]
    public void Random_codes_cover_the_whole_range_including_leading_zeros()
    {
        var generator = new RandomOtpCodeGenerator();
        var codes = Enumerable.Range(0, 3000).Select(_ => generator.Next()).ToArray();

        codes.Distinct().Count().ShouldBeGreaterThan(2000);
        codes.ShouldContain(c => c.StartsWith('0'));
    }

    [Fact]
    public void The_fixed_generator_always_returns_its_code()
    {
        var generator = new FixedOtpCodeGenerator("1234");
        generator.Next().ShouldBe("1234");
        generator.Next().ShouldBe("1234");
    }
}
