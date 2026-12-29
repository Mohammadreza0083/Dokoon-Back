using System.Text.Json;

namespace Dokoon.RepoTests;

/// <summary>
/// Owner decision 39: Nain, Shahreza and Jam exist and only Nain is active. Each zone is a circle around the
/// centre, wide enough for the places the owner named. Coordinates come from OpenStreetMap.
/// </summary>
public sealed class ServiceCitySeedTests
{
    private const string Nain = "\u0646\u0627\u06cc\u06cc\u0646";
    private const string Shahreza = "\u0634\u0647\u0631\u0636\u0627";
    private const string Jam = "\u062c\u0645";

    [Fact]
    public void Only_Nain_is_active_and_it_is_the_first_city()
    {
        using var doc = JsonDocument.Parse(RepoFiles.Read("deploy/db/seed/geo-dev.geojson"));
        var cities = doc.RootElement.GetProperty("features").EnumerateArray().Select(f => f.GetProperty("properties"))
            .Select(p => (Name: p.GetProperty("city").GetString(), Active: p.GetProperty("active").GetBoolean(),
                Sort: p.GetProperty("sortOrder").GetInt32())).ToArray();

        cities.ShouldBe([(Nain, true, 0), (Shahreza, false, 1), (Jam, false, 2)]);
    }

    [Theory]
    [InlineData(Nain, 32.8398, 53.1410)] // Bafran
    [InlineData(Nain, 32.8670, 53.1148)] // Mohammadieh
    [InlineData(Nain, 32.8611, 53.0860)]
    [InlineData(Jam, 27.8433, 52.3216)] // Aliabad
    [InlineData(Jam, 27.8263, 52.3264)]
    [InlineData(Shahreza, 32.0116, 51.8652)]
    public void A_named_place_is_inside_its_city_with_a_kilometre_to_spare(string city, double lat, double lng)
    {
        var ring = Ring(city);
        foreach (var (north, east) in new[] { (0d, 0d), (1d, 0d), (-1d, 0d), (0d, 1d), (0d, -1d) })
        {
            Covers(ring, lat + (north / 111.2), lng + (east / (111.2 * Math.Cos(lat * Math.PI / 180)))).ShouldBeTrue();
        }
    }

    [Fact]
    public void Every_seeded_place_is_in_the_active_city()
    {
        var ring = Ring(Nain);
        foreach (var file in new[] { "catalog-dev.json", "dispatch-dev.json", "ordering-dev.json" })
        {
            using var doc = JsonDocument.Parse(RepoFiles.Read($"deploy/db/seed/{file}"));
            var places = Places(doc.RootElement).ToArray();
            places.ShouldNotBeEmpty();
            places.ShouldAllBe(place => Covers(ring, place.Lat, place.Lng), file);
        }
    }

    [Fact]
    public void The_loader_reads_activity_and_radius_and_moves_databases_that_still_have_the_old_test_city()
    {
        var script = RepoFiles.Read("scripts/seed-dev.sh");

        script.ShouldContain("tr -d '\\r\\n' < deploy/db/seed/geo-dev.geojson | sed 's/\\\\/\\\\\\\\/g'");
        script.ShouldContain("(feature->'properties'->>'active')::boolean");
        script.ShouldContain("(feature->'properties'->>'radiusKm')::double precision");
        script.ShouldContain("Tehran (development)");
    }

    private static (double Lng, double Lat)[] Ring(string city)
    {
        using var doc = JsonDocument.Parse(RepoFiles.Read("deploy/db/seed/geo-dev.geojson"));
        return doc.RootElement.GetProperty("features").EnumerateArray()
            .Single(f => f.GetProperty("properties").GetProperty("city").GetString() == city)
            .GetProperty("geometry").GetProperty("coordinates")[0].EnumerateArray()
            .Select(p => (p[0].GetDouble(), p[1].GetDouble())).ToArray();
    }

    private static IEnumerable<(double Lat, double Lng)> Places(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("lat", out var lat) && element.TryGetProperty("lng", out var lng))
            {
                yield return (lat.GetDouble(), lng.GetDouble());
            }

            foreach (var place in element.EnumerateObject().SelectMany(property => Places(property.Value)))
            {
                yield return place;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var place in element.EnumerateArray().SelectMany(Places))
            {
                yield return place;
            }
        }
    }

    private static bool Covers((double Lng, double Lat)[] ring, double lat, double lng)
    {
        var inside = false;
        for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
        {
            var (a, b) = (ring[i], ring[j]);
            if (a.Lat > lat != b.Lat > lat && lng < ((b.Lng - a.Lng) * (lat - a.Lat) / (b.Lat - a.Lat)) + a.Lng)
            {
                inside = !inside;
            }
        }

        return inside;
    }
}
