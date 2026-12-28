using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests;

public sealed class AdminShebaRequestHandlerTests
{
    private const string Current = "IR890000000000000012344567";
    private const string NewAccount = "IR580000000000000098765432";
    private const string Reason = "  Holder checked by the reviewer  ";
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 8, 0, 0, TimeSpan.Zero);
    private readonly Guid _actor = Ids.New();
    private readonly Guid _user = Ids.New();
    private readonly IAdminCityScope _scopes = Substitute.For<IAdminCityScope>();
    private readonly IAdminRiskConfirmation _risk = Substitute.For<IAdminRiskConfirmation>();
    private readonly IAdminShebaRequests _requests = Substitute.For<IAdminShebaRequests>();
    private readonly IRestaurantApplications _applications = Substitute.For<IRestaurantApplications>();
    private readonly ICouriers _couriers = Substitute.For<ICouriers>();
    private readonly IShebaHolderLookup _holders = Substitute.For<IShebaHolderLookup>();

    public AdminShebaRequestHandlerTests()
    {
        _scopes.GetAsync(_actor, Arg.Any<CancellationToken>()).Returns(new AdminCityScope(null));
        _risk.VerifyAsync(_actor, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
    }

    private AdminShebaRequestHandler Handler() => new(_scopes, _risk, _requests, _applications, _couriers, _holders, new FixedClock(Now));

    private DecideShebaRequestCommand Decide(Guid id, string decision) => new(_actor, id, decision, Reason, "secret-value");

    private (ShebaChangeRequest Request, Courier Courier) CourierRequest()
    {
        var courier = Courier.RegisterIndependent(_user, new IndependentCourierRegistration("Test Courier",
            NationalId.Create("1234567891").Value, "12\u062834567", VehicleType.Car, Sheba.Create(Current).Value), Now).Value;
        courier.Approve(Now).IsSuccess.ShouldBeTrue();
        var request = ShebaChangeRequest.Request(_user, DocumentOwner.Courier, Current, NewAccount, false, Now).Value;
        _couriers.FindAsync(_user, Arg.Any<CancellationToken>()).Returns(courier);
        _requests.FindForUpdateAsync(request.Id, Arg.Any<CancellationToken>()).Returns(request);
        return (request, courier);
    }

    [Fact]
    public async Task Approval_moves_the_account_and_raises_one_masked_decision()
    {
        var (request, courier) = CourierRequest();
        _holders.HolderNameAsync(NewAccount, Arg.Any<CancellationToken>()).Returns(" Test  Courier ");

        var result = await Handler().Handle(Decide(request.Id, "APPROVE"), CancellationToken.None);

        result.Value.Status.ShouldBe("APPROVED");
        result.Value.HolderMatches.ShouldBeTrue();
        courier.Sheba.ShouldBe(NewAccount);
        (request.DecidedBy, request.DecisionReason, request.DecidedAt).ShouldBe((_actor, Reason.Trim(), Now));
        var decided = request.DomainEvents.OfType<ShebaChangeDecided>().ShouldHaveSingleItem();
        decided.Approved.ShouldBeTrue();
        decided.ToString().ShouldNotContain(NewAccount);
        decided.ToString().ShouldNotContain(Current);
    }

    [Fact]
    public async Task Rejection_keeps_the_account_and_an_unknown_holder_never_matches()
    {
        var (request, courier) = CourierRequest();

        var result = await Handler().Handle(Decide(request.Id, "REJECT"), CancellationToken.None);

        (result.Value.Status, result.Value.HolderMatches, result.Value.HolderName).ShouldBe(("REJECTED", false, string.Empty));
        courier.Sheba.ShouldBe(Current);
        request.DomainEvents.OfType<ShebaChangeDecided>().ShouldHaveSingleItem().Approved.ShouldBeFalse();
    }

    [Fact]
    public async Task A_decided_or_unknown_request_is_a_conflict()
    {
        var (request, courier) = CourierRequest();
        await Handler().Handle(Decide(request.Id, "REJECT"), CancellationToken.None);

        (await Handler().Handle(Decide(request.Id, "APPROVE"), CancellationToken.None)).Error.ShouldBe(OnboardingErrors.ShebaRequestNotPending);
        (await Handler().Handle(Decide(Ids.New(), "APPROVE"), CancellationToken.None)).Error.ShouldBe(OnboardingErrors.ShebaRequestNotPending);
        courier.Sheba.ShouldBe(Current);
    }

    [Fact]
    public async Task An_applicant_who_is_gone_can_only_be_rejected()
    {
        var (request, _) = CourierRequest();
        _couriers.FindAsync(_user, Arg.Any<CancellationToken>()).Returns((Courier?)null);

        (await Handler().Handle(Decide(request.Id, "APPROVE"), CancellationToken.None)).Error.ShouldBe(OnboardingErrors.ShebaApplicantNotEligible);
        request.Status.ShouldBe(ShebaChangeStatus.Pending);
        (await Handler().Handle(Decide(request.Id, "REJECT"), CancellationToken.None)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_city_scope_is_refused_before_the_password_is_checked()
    {
        _scopes.GetAsync(_actor, Arg.Any<CancellationToken>()).Returns(new AdminCityScope(Ids.New()));

        (await Handler().Handle(Decide(Ids.New(), "APPROVE"), CancellationToken.None)).Error.Code.ShouldBe("FORBIDDEN_ROLE");
        (await Handler().Handle(new ListShebaRequestsQuery(_actor, "PENDING", 1, 20), CancellationToken.None)).Error.Code.ShouldBe("FORBIDDEN_ROLE");
        (await Handler().Handle(new AuthorizeShebaDecisionQuery(_actor), CancellationToken.None)).Error.Code.ShouldBe("FORBIDDEN_ROLE");
        await _risk.DidNotReceiveWithAnyArgs().VerifyAsync(default, default!, default);
    }

    [Fact]
    public async Task A_failed_confirmation_never_loads_the_request()
    {
        var refused = new Error("CONFIRM_PASSWORD_INVALID", "Wrong.", ErrorKind.Validation);
        _risk.VerifyAsync(_actor, Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Result.Failure(refused));

        (await Handler().Handle(Decide(Ids.New(), "APPROVE"), CancellationToken.None)).Error.ShouldBe(refused);
        await _requests.DidNotReceiveWithAnyArgs().FindForUpdateAsync(default, default);
    }

    [Fact]
    public void An_account_number_typed_into_the_reason_is_removed()
    {
        var request = ShebaChangeRequest.Request(_user, DocumentOwner.Courier, Current, NewAccount, false, Now).Value;

        request.Reject(Current, _actor, $"Not {NewAccount} but {Current}", Now).IsSuccess.ShouldBeTrue();

        request.DecisionReason.ShouldBe("Not IR**** but IR****");
    }

    [Theory]
    [InlineData("IR580120000000000098765432", "\u0645\u0644\u062A")]
    [InlineData("IR580000000000000098765432", "")]
    public void The_bank_comes_from_the_account_number(string sheba, string bank) => IranianBanks.NameOf(sheba).ShouldBe(bank);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
