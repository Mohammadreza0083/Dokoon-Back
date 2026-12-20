using Dokoon.Modules.Support.Application;

namespace Dokoon.Modules.Support.Tests;

public sealed class TicketInputTests
{
    [Theory]
    [InlineData(" ", false)]
    [InlineData("hello", true)]
    public void Rejects_empty_messages(string text, bool valid)
    {
        var request = new SendMessageCommand(new(Guid.Empty, "CUSTOMER"), Guid.Empty, text);
        new SendMessageValidator().Validate(request).IsValid.ShouldBeFalse();
        request = request with { Owner = new(Dokoon.SharedKernel.Ids.New(), "CUSTOMER"), Id = Dokoon.SharedKernel.Ids.New() };
        new SendMessageValidator().Validate(request).IsValid.ShouldBe(valid);
    }
}
