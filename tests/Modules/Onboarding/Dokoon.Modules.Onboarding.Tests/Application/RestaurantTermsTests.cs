using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Onboarding.Application.Registration;

namespace Dokoon.Modules.Onboarding.Tests.Application;

public sealed class RestaurantTermsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("current", true)]
    [InlineData("previous", false)]
    public async Task Active_manager_can_accept_only_the_current_terms(string version, bool accepted)
    {
        var manager = Ids.New();
        var ct = TestContext.Current.CancellationToken;
        var terms = Substitute.For<IPartnerTerms>();
        terms.GetCurrentVersionAsync(ct).Returns("current");
        var restaurants = Substitute.For<IManagedRestaurantDirectory>();
        restaurants.HasActiveForManagerAsync(manager, ct).Returns(true);
        var history = Substitute.For<IRestaurantTermsAcceptance>();

        var confirmation = new RestaurantTermsConfirmation(terms, restaurants, history, new FixedTime(Now));
        var result = await confirmation.AcceptAsync(manager, version, ct);

        result.IsSuccess.ShouldBe(accepted);
        if (accepted)
        {
            await history.Received(1).RecordAsync(manager, "current", Now, false, ct);
        }
        else
        {
            result.Error.Code.ShouldBe("TERMS_VERSION_MISMATCH");
            await history.DidNotReceiveWithAnyArgs().RecordAsync(default, default!, default, default, default);
        }
    }

    private sealed class FixedTime(DateTimeOffset instant) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instant;
    }
}
