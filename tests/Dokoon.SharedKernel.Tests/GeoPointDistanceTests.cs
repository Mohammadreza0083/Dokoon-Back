namespace Dokoon.SharedKernel.Tests;

public sealed class GeoPointDistanceTests
{
    [Fact]
    public void Tehran_landmarks_are_about_14_4_km_apart()
    {
        var azadi = GeoPoint.Create(35.6997, 51.3380).Value;
        var tajrish = GeoPoint.Create(35.8040, 51.4330).Value;

        azadi.DistanceKmTo(tajrish).ShouldBe(14.4, 0.2);
    }

    [Fact]
    public void A_point_is_zero_km_from_itself()
    {
        var point = GeoPoint.Create(35.6997, 51.3380).Value;

        point.DistanceKmTo(point).ShouldBe(0);
    }
}
