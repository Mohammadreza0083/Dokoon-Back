namespace Dokoon.SharedKernel.Tests;

public sealed class GeoPointTests
{
    [Theory]
    [InlineData(35.6892, 51.3890)]
    [InlineData(-90, -180)]
    [InlineData(90, 180)]
    [InlineData(0, 0)]
    public void A_point_inside_the_ranges_is_created(double lat, double lng)
    {
        var point = GeoPoint.Create(lat, lng);

        point.IsSuccess.ShouldBeTrue();
        point.Value.Lat.ShouldBe(lat);
        point.Value.Lng.ShouldBe(lng);
    }

    [Theory]
    [InlineData(90.0001, 0)]
    [InlineData(-90.0001, 0)]
    [InlineData(0, 180.0001)]
    [InlineData(0, -180.0001)]
    [InlineData(double.NaN, 0)]
    [InlineData(0, double.NaN)]
    [InlineData(double.PositiveInfinity, 0)]
    [InlineData(0, double.NegativeInfinity)]
    public void A_point_outside_the_ranges_is_refused(double lat, double lng)
        => GeoPoint.Create(lat, lng).Error.ShouldBe(GeoPoint.Invalid);

    [Fact]
    public void Points_compare_by_value()
        => GeoPoint.Create(35.7, 51.4).Value.ShouldBe(GeoPoint.Create(35.7, 51.4).Value);

    [Fact]
    public void The_error_is_a_validation_error_with_a_contract_code()
    {
        GeoPoint.Invalid.Code.ShouldBe("GEO_INVALID");
        GeoPoint.Invalid.Kind.ShouldBe(ErrorKind.Validation);
    }
}
