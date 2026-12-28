using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Dokoon.Modules.Payments.Tests;

public sealed class BrowserGatewayActionHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
    private readonly IBrowserGatewayActionStore _actions = Substitute.For<IBrowserGatewayActionStore>();
    private readonly IAdminRiskConfirmation _confirmation = Substitute.For<IAdminRiskConfirmation>();
    private readonly PaymentGatewaySetting _lost = Enabled(GatewayKinds.Zibal);
    private readonly PaymentGatewaySetting _active = Enabled(GatewayKinds.Zarinpal);

    [Fact]
    public async Task The_gateway_standing_in_for_a_default_without_credential_cannot_be_disabled()
    {
        var result = await Handler().Handle(Disable(_active), CancellationToken.None);

        result.Error.Code.ShouldBe("LAST_DEFAULT");
        _active.Enabled.ShouldBeTrue();
    }

    [Fact]
    public async Task Disabling_a_default_without_credential_stores_the_active_gateway_as_default()
    {
        var result = await Handler().Handle(Disable(_lost), CancellationToken.None);

        result.Value.Status.ShouldBe("OFF");
        result.Value.IsDefault.ShouldBeFalse();
        _lost.IsDefault.ShouldBeFalse();
        _active.IsDefault.ShouldBeTrue();
        await _actions.Received(1).ReleaseDefaultAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_wrong_password_reads_and_changes_nothing()
    {
        var handler = Handler();
        _confirmation.VerifyAsync(default, default!, default).ReturnsForAnyArgs(Result.Failure(AdminActionErrors.InvalidPassword));

        (await handler.Handle(Disable(_lost), CancellationToken.None)).Error.Code.ShouldBe("CONFIRM_PASSWORD_INVALID");

        _actions.ReceivedCalls().ShouldBeEmpty();
    }

    private BrowserGatewayActionHandler Handler()
    {
        _lost.SetDefault(true);
        _actions.ListForUpdateAsync(default).ReturnsForAnyArgs([_lost, _active]);
        _actions.ReplayAsync(default, default, default).ReturnsForAnyArgs((GatewayActionReplay?)null);
        _actions.ClearReceivedCalls();
        _confirmation.VerifyAsync(default, default!, default).ReturnsForAnyArgs(Result.Success());
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(default, default).ReturnsForAnyArgs(new AdminCityScope(null));
        var store = Substitute.For<IBrowserGatewayStore>();
        store.ActivityAsync(default, default).ReturnsForAnyArgs(new Dictionary<string, BrowserGatewayActivity>());
        var plugin = Substitute.For<IPaymentGateway>();
        plugin.IsConfigured.Returns(true);
        var registry = Substitute.For<IPaymentGatewayRegistry>();
        registry.Find(GatewayKinds.Zibal).Returns((IPaymentGateway?)null);
        registry.Find(GatewayKinds.Zarinpal).Returns(plugin);
        return new(scopes, _confirmation, store, _actions, registry, new FakeTimeProvider(Now));
    }

    private static PaymentGatewaySetting Enabled(string kind)
    {
        var setting = PaymentGatewaySetting.Add(kind, 10, Now).Value;
        setting.Enable(true, Now).IsSuccess.ShouldBeTrue();
        return setting;
    }

    private static ChangeBrowserGatewayStatus Disable(PaymentGatewaySetting setting)
        => new(Ids.New(), setting.Id, Ids.New(), new("OFF", "Planned gateway change", Ids.New().ToString()), null);
}
