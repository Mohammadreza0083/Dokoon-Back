using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Support.Application;
using Dokoon.SharedKernel;
using NSubstitute;

namespace Dokoon.Modules.Support.Tests;

public sealed class SupportSettingsTests
{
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
