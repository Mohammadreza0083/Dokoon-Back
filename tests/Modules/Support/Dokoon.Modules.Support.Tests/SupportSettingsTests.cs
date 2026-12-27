using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Support.Application;
using Dokoon.SharedKernel;
using NSubstitute;

namespace Dokoon.Modules.Support.Tests;

public sealed class SupportSettingsTests
{
    [Theory]
    [InlineData(" irregular ", false)]
    [InlineData(" clear note ", true)]
    public void Settings_require_at_least_ten_reason_characters_after_trimming(string reason, bool valid)
    {
        var request = new SaveSettingsCommand(Ids.New(), SupportOptions.Defaults(), reason, "fixture");

        new SaveSettingsValidator().Validate(request).IsValid.ShouldBe(valid);
    }

    [Fact]
    public async Task City_assignment_cannot_write_global_support_settings()
    {
        var actor = Ids.New();
        var scope = Substitute.For<IAdminCityScope>();
        var ct = TestContext.Current.CancellationToken;
        scope.GetAsync(actor, ct).Returns(new AdminCityScope(Ids.New()));
        var repository = Substitute.For<ISupportSettings>();
        var handler = new SaveSettingsHandler(scope, Substitute.For<IAdminRiskConfirmation>(), repository);
        var result = await handler.Handle(new(actor, SupportOptions.Defaults(), "Update", "test"), ct);
        result.Error.ShouldBe(CommonErrors.Forbidden);
        repository.ReceivedCalls().ShouldBeEmpty();
    }
}
