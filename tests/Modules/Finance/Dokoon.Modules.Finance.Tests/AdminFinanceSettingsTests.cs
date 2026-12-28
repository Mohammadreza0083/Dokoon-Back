using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Finance.Tests;

public sealed class AdminFinanceSettingsTests
{
    private static readonly Guid Actor = Ids.New();
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);
    private static readonly GlobalFinancePolicy Saved = new(12, 3_000_000, 80, null, [new(null, 9_000)]);

    private static readonly FinanceSettingsInput Valid = new(12.5m, 0, 100, new(0, 0.5), [new(2, 0), new(null, 1_000_000)],
        "Valid settings change", "secret-value");

    public static TheoryData<FinanceSettingsInput> InvalidInputs => new(
        Valid with { DefaultCommissionRate = null },
        Valid with { CourierCommissionRate = -0.01m },
        Valid with { CourierCommissionRate = 100.01m },
        Valid with { CourierCommissionRate = 12.345m },
        Valid with { DefaultCommissionRate = -0.01m },
        Valid with { DefaultCommissionRate = 100.01m },
        Valid with { DefaultCommissionRate = 12.345m },
        Valid with { DefaultDebtCap = -1 },
        Valid with { DebtWarnPercent = null },
        Valid with { DebtWarnPercent = 0 },
        Valid with { DebtWarnPercent = 101 },
        Valid with { OwnCourierLimits = new(null, 1) },
        Valid with { OwnCourierLimits = new(-1, 1) },
        Valid with { OwnCourierLimits = new(1, 0) },
        Valid with { CourierFeeTiers = [new(2, 1)] },
        Valid with { CourierFeeTiers = [new(null, 1), new(null, 1)] },
        Valid with { CourierFeeTiers = [new(3, 1), new(3, 1), new(null, 1)] },
        Valid with { CourierFeeTiers = [new(101, 1), new(null, 1)] },
        Valid with { CourierFeeTiers = [new(null, 1_000_001)] },
        Valid with { CourierFeeTiers = [new(null, null)] },
        Valid with { CourierFeeTiers = [null] },
        Valid with { CourierFeeTiers = [.. Enumerable.Range(1, 12).Select(km => new CourierFeeTierInput(km, 1)), new(null, 1)] },
        Valid with { Reason = "   too short   " },
        Valid with { Reason = new string('x', 501) },
        Valid with { Password = "" });

    [Fact]
    public void The_platform_rate_is_exposed_with_twelve_percent_as_the_initial_value()
    {
        var policy = System.Text.Json.JsonSerializer.SerializeToElement(Saved, System.Text.Json.JsonSerializerOptions.Web);
        policy.TryGetProperty("courierCommissionRate", out var rate).ShouldBeTrue();
        rate.GetDecimal().ShouldBe(12m);
        var legacy = System.Text.Json.JsonSerializer.Deserialize<GlobalFinancePolicy>("""{"defaultCommissionRate":12,"defaultDebtCap":null,"debtWarnPercent":80,"ownCourierLimits":null,"courierFeeTiers":[]}""", System.Text.Json.JsonSerializerOptions.Web);
        legacy!.CourierCommissionRate.ShouldBe(12m);
    }

    [Fact]
    public async Task Setting_and_then_omitting_the_courier_rate_preserves_the_rate()
    {
        var (handler, _, _) = Handler(null, Result.Success());
        var result = await handler.Handle(new UpdateAdminFinanceSettings(Actor, Valid with { CourierCommissionRate = 17.25m }, null),
            TestContext.Current.CancellationToken);
        result.Value.CourierCommissionRate.ShouldBe(17.25m);
        var (existing, _, _) = Handler(null, Result.Success(), Saved with { CourierCommissionRate = 17.25m });
        (await existing.Handle(new UpdateAdminFinanceSettings(Actor, Valid, null), TestContext.Current.CancellationToken))
            .Value.CourierCommissionRate.ShouldBe(17.25m);
    }

    [Theory]
    [MemberData(nameof(InvalidInputs))]
    public void Out_of_contract_values_are_rejected(FinanceSettingsInput input)
        => new UpdateAdminFinanceSettingsValidator().Validate(new UpdateAdminFinanceSettings(Actor, input, null)).IsValid.ShouldBeFalse();

    [Fact]
    public void Contract_limits_are_accepted()
    {
        var validator = new UpdateAdminFinanceSettingsValidator();
        FinanceSettingsInput[] inputs = [Valid, Valid with { DefaultDebtCap = null, OwnCourierLimits = null, CourierFeeTiers = [] },
            Valid with { CourierFeeTiers = null }];
        inputs.ShouldAllBe(input => validator.Validate(new UpdateAdminFinanceSettings(Actor, input, "127.0.0.1")).IsValid);
    }

    [Fact]
    public async Task Omitted_tiers_keep_the_saved_ones_and_the_change_is_recorded_with_its_reason()
    {
        var (handler, store, audit) = Handler(cityId: null, Result.Success());

        var result = await handler.Handle(new UpdateAdminFinanceSettings(Actor,
            Valid with { CourierFeeTiers = null, Reason = "  Valid settings change " }, "127.0.0.1"), TestContext.Current.CancellationToken);

        result.Value.CourierFeeTiers.ShouldBe(Saved.CourierFeeTiers);
        store.Received(1).Append(Saved, result.Value, new SettingsChange(Actor, Now, "Valid settings change", "127.0.0.1"));
        await audit.Received(1).WriteAsync(Actor, "finance.settings.updated", "global", Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_city_admin_or_a_wrong_password_changes_nothing(bool cityAdmin)
    {
        var (handler, store, audit) = Handler(cityAdmin ? Ids.New() : null, Result.Failure(AdminActionErrors.InvalidPassword));

        var result = await handler.Handle(new UpdateAdminFinanceSettings(Actor, Valid, null), TestContext.Current.CancellationToken);

        result.Error.Code.ShouldBe(cityAdmin ? "FORBIDDEN_ROLE" : AdminActionErrors.InvalidPassword.Code);
        store.DidNotReceiveWithAnyArgs().Append(default(GlobalFinancePolicy)!, default!, default!);
        await audit.DidNotReceiveWithAnyArgs().WriteAsync(default, default!, default!, default);
    }

    [Fact]
    public void The_request_text_never_contains_the_password()
        => new UpdateAdminFinanceSettings(Actor, Valid, null).ToString().ShouldNotContain(Valid.Password!);

    [Theory]
    [InlineData(0, 5_000)]
    [InlineData(2, 5_000)]
    [InlineData(2.01, 8_000)]
    [InlineData(50, 12_000)]
    public void A_tier_includes_its_upper_distance(double distance, long fee)
        => CourierFeeTier.FeeAt([new(2, 5_000), new(4, 8_000), new(null, 12_000)], distance).ShouldBe(fee);

    [Fact]
    public void Without_tiers_there_is_no_distance_fee() => CourierFeeTier.FeeAt([], 1).ShouldBeNull();

    [Theory]
    [InlineData(799, 1_000L, "ok")]
    [InlineData(800, 1_000L, "warn")]
    [InlineData(1_000, 1_000L, "capped")]
    [InlineData(long.MaxValue, long.MaxValue, "capped")]
    [InlineData(5_000_000, null, "ok")]
    public void The_debt_level_follows_the_cap_and_the_warning_percent(long outstanding, long? cap, string level)
        => CashDebtLimit.LevelOf(outstanding, cap, 80).ShouldBe(level);

    private static (AdminFinanceSettingsHandler Handler, IFinanceSettingsStore Store, IAdminAuditLog Audit) Handler(Guid? cityId, Result confirmed, GlobalFinancePolicy? saved = null)
    {
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(new AdminCityScope(cityId));
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        confirmation.VerifyAsync(Actor, Valid.Password!, Arg.Any<CancellationToken>()).Returns(confirmed);
        var policy = Substitute.For<IGlobalFinancePolicy>();
        policy.ReadAsync(Arg.Any<CancellationToken>()).Returns(saved ?? Saved);
        var store = Substitute.For<IFinanceSettingsStore>();
        var audit = Substitute.For<IAdminAuditLog>();
        return (new AdminFinanceSettingsHandler(scopes, confirmation, policy, store, audit, new FakeTimeProvider(Now)), store, audit);
    }
}
