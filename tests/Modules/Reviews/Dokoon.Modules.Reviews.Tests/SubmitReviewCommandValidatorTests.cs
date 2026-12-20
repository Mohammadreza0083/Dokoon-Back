using Dokoon.Modules.Reviews.Application;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Reviews.Tests;

public sealed class SubmitReviewCommandValidatorTests
{
    [Theory]
    [InlineData("  ")]
    [InlineData("Arrived hot")]
    [InlineData(null)]
    public void Accepts_valid_optional_text(string? text)
    {
        var command = new SubmitReviewCommand(Ids.New(), Ids.New(), 5, text);

        new SubmitReviewCommandValidator().Validate(command).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Rejects_embedded_nul_in_text()
    {
        var command = new SubmitReviewCommand(Ids.New(), Ids.New(), 5, "Arrived\0hot");

        var error = new SubmitReviewCommandValidator().Validate(command).Errors.ShouldHaveSingleItem();

        error.PropertyName.ShouldBe(nameof(SubmitReviewCommand.Text));
    }
}
