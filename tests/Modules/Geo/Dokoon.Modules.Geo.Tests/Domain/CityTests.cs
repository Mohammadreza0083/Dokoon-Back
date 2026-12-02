using Dokoon.Modules.Geo.Domain.Cities;

namespace Dokoon.Modules.Geo.Tests.Domain;

public sealed class CityTests
{
    private static readonly GeoPoint Tehran = GeoPoint.Create(35.6892, 51.3890).Value;

    [Fact]
    public void A_new_city_is_active_and_stores_its_center_as_lng_lat()
    {
        var city = City.Create("Tehran", Tehran, sortOrder: 1);

        city.Id.ShouldNotBe(Guid.Empty);
        city.Name.ShouldBe("Tehran");
        city.IsActive.ShouldBeTrue();
        city.SortOrder.ShouldBe(1);
        city.Center.X.ShouldBe(51.3890); // longitude
        city.Center.Y.ShouldBe(35.6892); // latitude
        city.Center.SRID.ShouldBe(City.Srid);
    }

    [Fact]
    public void The_name_is_trimmed()
        => City.Create("  Karaj ", Tehran, 2).Name.ShouldBe("Karaj");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_city_needs_a_name(string name)
        => Should.Throw<ArgumentException>(() => City.Create(name, Tehran, 1));

    [Fact]
    public void A_name_longer_than_the_limit_is_refused()
        => Should.Throw<ArgumentException>(() => City.Create(new string('n', City.MaxNameLength + 1), Tehran, 1));

    [Fact]
    public void A_city_can_be_deactivated_and_activated_again()
    {
        var city = City.Create("Tehran", Tehran, 1);

        city.Deactivate();
        city.IsActive.ShouldBeFalse();

        city.Activate();
        city.IsActive.ShouldBeTrue();
    }
}
