using Dokoon.Modules.Geo.Domain.Zones;
using NetTopologySuite.Geometries;

namespace Dokoon.Modules.Geo.Tests.Domain;

public sealed class ServiceZoneTests
{
    private static readonly Guid CityId = Guid.CreateVersion7();

    [Fact]
    public void A_valid_area_makes_an_active_zone()
    {
        var area = GeoShapes.Box(51.2, 35.6, 51.6, 35.8);

        var zone = ServiceZone.Create(CityId, "North", area);

        zone.Id.ShouldNotBe(Guid.Empty);
        zone.CityId.ShouldBe(CityId);
        zone.Name.ShouldBe("North");
        zone.IsActive.ShouldBeTrue();
        zone.Area.ShouldBe(area);
    }

    [Fact]
    public void The_area_must_use_wgs84()
        => Should.Throw<ArgumentException>(() => ServiceZone.Create(CityId, "North", GeoShapes.Box(51.2, 35.6, 51.6, 35.8, srid: 3857)));

    [Fact]
    public void A_self_intersecting_area_is_refused()
        => Should.Throw<ArgumentException>(() => ServiceZone.Create(CityId, "Bad", GeoShapes.BowTie()));

    [Fact]
    public void An_empty_area_is_refused()
        => Should.Throw<ArgumentException>(() => ServiceZone.Create(CityId, "Empty", new GeometryFactory(new PrecisionModel(), 4326).CreateMultiPolygon()));

    [Fact]
    public void A_zone_belongs_to_a_city()
        => Should.Throw<ArgumentException>(() => ServiceZone.Create(Guid.Empty, "North", GeoShapes.Box(51.2, 35.6, 51.6, 35.8)));

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void A_zone_needs_a_name(string name)
        => Should.Throw<ArgumentException>(() => ServiceZone.Create(CityId, name, GeoShapes.Box(51.2, 35.6, 51.6, 35.8)));

    [Fact]
    public void A_zone_can_be_deactivated()
    {
        var zone = ServiceZone.Create(CityId, "North", GeoShapes.Box(51.2, 35.6, 51.6, 35.8));
        zone.Deactivate();
        zone.IsActive.ShouldBeFalse();
    }
}
