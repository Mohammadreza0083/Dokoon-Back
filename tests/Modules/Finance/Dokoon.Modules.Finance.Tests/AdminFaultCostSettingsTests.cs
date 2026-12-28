using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Finance.Tests;

public sealed class AdminFaultCostSettingsTests
{
    private static readonly Guid Actor = Ids.New();
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    public static TheoryData<decimal?, bool> Percents => new()
    {
        { null, true }, { 0m, true }, { 100m, true }, { 15.25m, true }, { -0.01m, false }, { 100.01m, false }, { 1.234m, false },
    };

    [Theory]
    [MemberData(nameof(Percents))]
    public void The_percent_is_null_or_within_the_contract_range(decimal? percent, bool valid)
        => new UpdateAdminFaultCostSettingsValidator().Validate(new UpdateAdminFaultCostSettings(Actor,
            new FaultCostSettingsInput(percent, "Valid settings change", "secret-value"), null)).IsValid.ShouldBe(valid);

    [Fact]
    public void A_null_percent_follows_the_commission_of_the_restaurant()
    {
        new FaultCostPolicy(null).PercentFor(8.5m).ShouldBe(8.5m);
        new FaultCostPolicy(0).PercentFor(8.5m).ShouldBe(0);
        new FaultCostPolicy(15).PercentFor(8.5m).ShouldBe(15);
    }

    [Theory]
    [InlineData(false, true, null)]
    [InlineData(true, true, "FORBIDDEN_ROLE")]
    [InlineData(false, false, "CONFIRM_PASSWORD_INVALID")]
    public async Task Only_a_confirmed_global_admin_saves_a_change(bool cityAdmin, bool confirmed, string? error)
    {
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(new AdminCityScope(cityAdmin ? Ids.New() : null));
        var confirmation = Substitute.For<IAdminRiskConfirmation>();
        confirmation.VerifyAsync(Actor, "secret-value", Arg.Any<CancellationToken>())
            .Returns(confirmed ? Result.Success() : Result.Failure(AdminActionErrors.InvalidPassword));
        var faultCosts = Substitute.For<IFaultCostPolicy>();
        faultCosts.ReadAsync(Arg.Any<CancellationToken>()).Returns(new FaultCostPolicy(null));
        var finance = Substitute.For<IGlobalFinancePolicy>();
        finance.ReadAsync(Arg.Any<CancellationToken>()).Returns(new GlobalFinancePolicy(12, null, 80, null, []));
        var store = Substitute.For<IFinanceSettingsStore>();
        var audit = Substitute.For<IAdminAuditLog>();
        var handler = new AdminFaultCostSettingsHandler(scopes, confirmation, faultCosts, finance, store, audit, new FakeTimeProvider(Now));

        var result = await handler.Handle(new UpdateAdminFaultCostSettings(Actor,
            new FaultCostSettingsInput(15, "  Valid settings change ", "secret-value"), "127.0.0.1"), TestContext.Current.CancellationToken);

        if (error is null)
        {
            result.Value.ShouldBe(new FaultCostSettings(15, 12));
            store.Received(1).Append(new FaultCostPolicy(null), new FaultCostPolicy(15),
                new SettingsChange(Actor, Now, "Valid settings change", "127.0.0.1"));
            await audit.Received(1).WriteAsync(Actor, "finance.fault-costs.updated", "global", Arg.Any<CancellationToken>());
        }
        else
        {
            result.Error.Code.ShouldBe(error);
            store.DidNotReceiveWithAnyArgs().Append(default(FaultCostPolicy)!, default!, default!);
            await audit.DidNotReceiveWithAnyArgs().WriteAsync(default, default!, default!, default);
        }
    }
}
