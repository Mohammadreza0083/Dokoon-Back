using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;

namespace Dokoon.Modules.Identity.Tests.Domain;

public sealed class UserAndAudienceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_registered_user_is_active_and_keeps_the_canonical_phone()
    {
        var user = User.Register(PhoneNumber.Create("09121234567").Value, Now);

        user.Id.ShouldNotBe(Guid.Empty);
        user.Phone.ShouldBe("09121234567");
        user.Status.ShouldBe(UserStatus.Active);
        user.IsActive.ShouldBeTrue();
        user.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public void A_suspended_user_is_not_active()
    {
        var user = User.Register(PhoneNumber.Create("09121234567").Value, Now);
        user.Suspend();
        user.IsActive.ShouldBeFalse();
    }

    [Theory]
    [InlineData(Audience.Customer, "customer")]
    [InlineData(Audience.Restaurant, "restaurant")]
    [InlineData(Audience.Courier, "courier")]
    [InlineData(Audience.FleetManager, "fleet-manager")]
    [InlineData(Audience.Admin, "admin")]
    public void Audiences_have_stable_claim_names_that_round_trip(Audience audience, string name)
    {
        audience.ToClaim().ShouldBe(name);
        AudienceNames.TryParse(name, out var parsed).ShouldBeTrue();
        parsed.ShouldBe(audience);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Customer ")]
    [InlineData("root")]
    public void Unknown_audience_names_do_not_parse(string? name)
        => AudienceNames.TryParse(name, out _).ShouldBeFalse();
}
