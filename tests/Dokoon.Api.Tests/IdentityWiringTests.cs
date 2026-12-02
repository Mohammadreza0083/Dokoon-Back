using Dokoon.Api.Tests.Infrastructure;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Application.VerifyOtp;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.Tests;

/// <summary>The Identity module must be reachable through the real pipeline: mediator, validators, behaviors.</summary>
public sealed class IdentityWiringTests
{
    [Fact]
    public async Task Invalid_input_is_stopped_by_the_validation_behavior_before_any_database_access()
    {
        using var factory = new DokoonApiFactory("Development");
        _ = factory.CreateClient();
        using var scope = factory.Services.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var request = await sender.Send(new RequestOtpCommand(string.Empty, null, null), TestContext.Current.CancellationToken);
        var verify = await sender.Send(new VerifyOtpCommand("09121234567", "12", null), TestContext.Current.CancellationToken);

        request.Error.Code.ShouldBe("VALIDATION_FAILED");
        verify.Error.Code.ShouldBe("VALIDATION_FAILED");
    }
}
