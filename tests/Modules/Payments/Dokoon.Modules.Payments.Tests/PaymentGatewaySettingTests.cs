using Dokoon.Modules.Payments.Domain.Gateways;

namespace Dokoon.Modules.Payments.Tests;

public sealed class PaymentGatewaySettingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_known_gateway_starts_disabled_with_the_given_priority()
    {
        var setting = PaymentGatewaySetting.Add(GatewayKinds.Zibal, 12, Now).Value;

        setting.Kind.ShouldBe(GatewayKinds.Zibal);
        setting.Enabled.ShouldBeFalse();
        setting.Priority.ShouldBe(12);
    }

    [Fact]
    public void An_unknown_gateway_kind_is_rejected()
        => PaymentGatewaySetting.Add("unknown", 12, Now).Error.Code.ShouldBe("GATEWAY_KIND_UNKNOWN");

    [Fact]
    public void A_gateway_requires_configuration_before_enabling()
    {
        var setting = PaymentGatewaySetting.Add(GatewayKinds.Zibal, 12, Now).Value;

        setting.Enable(false, Now).Error.Code.ShouldBe("GATEWAY_NOT_CONFIGURED");
        setting.Enabled.ShouldBeFalse();

        setting.Enable(true, Now).IsSuccess.ShouldBeTrue();
        setting.Enabled.ShouldBeTrue();

        setting.Disable(Now);
        setting.Enabled.ShouldBeFalse();
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Priority_must_be_between_zero_and_one_hundred(int priority, bool valid)
    {
        PaymentGatewaySetting.Add(GatewayKinds.Zarinpal, priority, Now).IsSuccess.ShouldBe(valid);
        var setting = PaymentGatewaySetting.Add(GatewayKinds.Zarinpal, 12, Now).Value;

        setting.SetPriority(priority).IsSuccess.ShouldBe(valid);
        setting.Priority.ShouldBe(valid ? priority : 12);
    }

    [Fact]
    public void Activation_needs_a_test_that_passed_with_the_current_credential()
    {
        var setting = PaymentGatewaySetting.RegisterDraft(GatewayKinds.Zibal, "Main gateway", 1m, Now).Value;
        setting.IsDraft.ShouldBeTrue();
        setting.Activate("first", Now).Error.Code.ShouldBe("NOT_TESTED");

        setting.RecordPassedTest("first", Now);
        setting.Activate("second", Now).Error.Code.ShouldBe("NOT_TESTED");
        setting.Activate(null, Now).Error.Code.ShouldBe("NOT_TESTED");
        setting.Activate("first", Now).IsSuccess.ShouldBeTrue();
        setting.Enabled.ShouldBeTrue();
        setting.IsDraft.ShouldBeFalse();

        setting.Disable(Now);
        setting.Enable(true, Now, "second").Error.Code.ShouldBe("NOT_TESTED");
    }

    [Fact]
    public void A_directly_added_gateway_enters_the_tested_flow_once_the_panel_activates_it()
    {
        var setting = PaymentGatewaySetting.Add(GatewayKinds.Zibal, 1, Now).Value;
        setting.Activate("first", Now).Error.Code.ShouldBe("NOT_TESTED");
        setting.RecordPassedTest("first", Now);
        setting.Activate("first", Now).IsSuccess.ShouldBeTrue();

        setting.RequiresConnectionTest.ShouldBeTrue();
    }

    [Fact]
    public void Only_an_enabled_gateway_is_the_default_and_leaving_drops_the_mark()
    {
        var setting = PaymentGatewaySetting.Add(GatewayKinds.Zibal, 1, Now).Value;
        setting.SetDefault(true);
        setting.IsDefault.ShouldBeFalse();
        setting.Enable(true, Now);
        setting.SetDefault(true);
        setting.IsDefault.ShouldBeTrue();

        setting.Archive(Now);

        setting.IsDefault.ShouldBeFalse();
        setting.Enabled.ShouldBeFalse();
        setting.ArchivedAt.ShouldBe(Now);
    }

    [Fact]
    public void Restoring_an_archived_gateway_starts_over_as_an_untested_draft()
    {
        var setting = PaymentGatewaySetting.RegisterDraft(GatewayKinds.Zibal, "Main gateway", 1m, Now).Value;
        setting.RecordPassedTest("first", Now);
        setting.Activate("first", Now).IsSuccess.ShouldBeTrue();
        setting.Archive(Now);

        setting.RestoreDraft("Second start", 2m, Now);

        setting.ArchivedAt.ShouldBeNull();
        setting.IsDraft.ShouldBeTrue();
        setting.IsTested("first").ShouldBeFalse();
        setting.DisplayName.ShouldBe("Second start");
    }
}
