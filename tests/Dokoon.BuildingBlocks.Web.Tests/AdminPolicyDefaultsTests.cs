using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.BuildingBlocks.Web.Tests;

public sealed class AdminPolicyDefaultsTests
{
    [Fact]
    public async Task Unconfigured_city_scope_and_step_up_deny_access()
    {
        var services = new ServiceCollection();
        services.AddPermissionPolicies();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var actor = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;

        var access = await scope.ServiceProvider.GetRequiredService<IAdminCityScope>().GetAsync(actor, ct);
        var confirmation = await scope.ServiceProvider.GetRequiredService<IAdminRiskConfirmation>().VerifyAsync(actor, "", ct);

        access.ShouldBeNull();
        confirmation.Error.ShouldBe(CommonErrors.Forbidden);
    }
}
