using System.Text.Json;
using System.Xml.Linq;

namespace Dokoon.RepoTests;

/// <summary>E3 T0: development seed data for Geo, and Mapperly as the one DTO mapper.</summary>
public sealed class GroundworkTests
{
    private const string Seed = "deploy/db/seed/geo-dev.geojson";
    private const string Script = "scripts/seed-dev.sh";

    [Fact]
    public void Dev_geo_seed_is_a_feature_collection_of_closed_wgs84_polygons()
    {
        using var doc = JsonDocument.Parse(RepoFiles.Read(Seed));
        var root = doc.RootElement;

        root.GetProperty("type").GetString().ShouldBe("FeatureCollection");
        var features = root.GetProperty("features").EnumerateArray().ToArray();
        features.ShouldNotBeEmpty();
        foreach (var feature in features)
        {
            feature.GetProperty("properties").GetProperty("city").GetString().ShouldNotBeNullOrWhiteSpace();
            var geometry = feature.GetProperty("geometry");
            var type = geometry.GetProperty("type").GetString();
            type.ShouldBeOneOf("Polygon", "MultiPolygon");
            var polygons = type == "Polygon"
                ? [geometry.GetProperty("coordinates")]
                : geometry.GetProperty("coordinates").EnumerateArray().ToArray();
            foreach (var ring in polygons.SelectMany(p => p.EnumerateArray()))
            {
                var points = ring.EnumerateArray().Select(p => (Lng: p[0].GetDouble(), Lat: p[1].GetDouble())).ToArray();
                points.Length.ShouldBeGreaterThanOrEqualTo(4);
                points[0].ShouldBe(points[^1], "a ring must be closed");
                points.ShouldAllBe(p => p.Lng >= -180 && p.Lng <= 180 && p.Lat >= -90 && p.Lat <= 90);
            }
        }
    }

    [Fact]
    public void Dev_geo_seed_is_plain_ascii()
        => RepoFiles.Read(Seed).ShouldAllBe(c => c < 128);

    [Fact]
    public void Seed_script_is_idempotent_and_refuses_production()
    {
        var script = RepoFiles.Read(Script);

        script.ShouldContain("ON CONFLICT");
        script.ShouldContain("Development");
        script.ShouldContain("exit 1");
    }

    [Fact]
    public void Mapperly_is_centrally_versioned()
    {
        var props = XDocument.Parse(RepoFiles.Read("Directory.Packages.props"));

        props.Descendants("PackageVersion").Select(p => (string?)p.Attribute("Include")).ShouldContain("Riok.Mapperly");
    }
}
