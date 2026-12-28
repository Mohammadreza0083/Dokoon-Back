using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Application.Fleets;
using Dokoon.Modules.Onboarding.Domain;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Onboarding.Tests.Application;

public sealed class FleetPanelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);
    private readonly IFleets _fleets = Substitute.For<IFleets>();
    private readonly ICouriers _couriers = Substitute.For<ICouriers>();
    private readonly IUserDirectory _users = Substitute.For<IUserDirectory>();
    private readonly IUserProvisioning _provisioning = Substitute.For<IUserProvisioning>();
    private readonly Guid _managerId = Ids.New();

    private FleetPanelHandler Handler() => new(_fleets, _couriers, _users, _provisioning, new FakeTimeProvider(Now));

    private AddFleetDriverCommand Command()
        => new(_managerId, new AddFleetDriverInput("Test Driver", "09121234567", null));

    [Fact]
    public async Task A_suspended_fleet_does_not_provision_a_user()
    {
        var fleet = Fleet.Create("Test Fleet", FleetType.Taxi, _managerId, Now).Value;
        fleet.Suspend();
        _fleets.FindByManagerAsync(_managerId, Arg.Any<CancellationToken>()).Returns(fleet);

        var result = await Handler().Handle(Command(), TestContext.Current.CancellationToken);

        result.Error.Code.ShouldBe("FLEET_SUSPENDED");
        await _provisioning.DidNotReceive().EnsureUserAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_large_fleet_can_still_add_a_driver()
    {
        var fleet = Fleet.Create("Test Fleet", FleetType.Taxi, _managerId, Now).Value;
        _fleets.FindByManagerAsync(_managerId, Arg.Any<CancellationToken>()).Returns(fleet);
        _couriers.CountForFleetAsync(fleet.Id, Arg.Any<CancellationToken>()).Returns(5_000);
        _provisioning.EnsureUserAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>()).Returns(Ids.New());

        var result = await Handler().Handle(Command(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        await _provisioning.Received(1).EnsureUserAsync(Arg.Any<PhoneNumber>(), Arg.Any<CancellationToken>());
    }
}
