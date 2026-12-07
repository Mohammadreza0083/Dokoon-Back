using System.Text.Json;

namespace Dokoon.RepoTests;

/// <summary>
/// E4 T2: restaurants exist only from the development seed until E5 onboarding (owner decision 4,
/// 2026-12-07). The seed sits inside the dev geo city, is ASCII, and loads only in Development.
/// </summary>
public sealed class CatalogSeedTests
{
    private const string Seed = "deploy/db/seed/catalog-dev.json";
    private const string GeoSeed = "deploy/db/seed/geo-dev.geojson";
    private const string Script = "scripts/seed-dev.sh";

    [Fact]
    public void The_catalog_seed_has_three_restaurants_in_the_dev_city_with_managers_and_menus()
    {
        using var doc = JsonDocument.Parse(RepoFiles.Read(Seed));
        using var geo = JsonDocument.Parse(RepoFiles.Read(GeoSeed));
        var cityId = geo.RootElement.GetProperty("features")[0].GetProperty("properties").GetProperty("cityId").GetString();

        var restaurants = doc.RootElement.GetProperty("restaurants").EnumerateArray().ToArray();
        restaurants.Length.ShouldBe(3);
        foreach (var r in restaurants)
        {
            Guid.TryParse(r.GetProperty("id").GetString(), out _).ShouldBeTrue();
            r.GetProperty("cityId").GetString().ShouldBe(cityId);
            r.GetProperty("managerPhone").GetString()!.ShouldMatch(@"^0912000000\d$");
            r.GetProperty("location").GetProperty("lat").GetDouble().ShouldBeInRange(35.6, 35.8);
            r.GetProperty("location").GetProperty("lng").GetDouble().ShouldBeInRange(51.3, 51.5);
            r.GetProperty("categories").GetArrayLength().ShouldBeGreaterThan(0);
            r.GetProperty("categories")[0].GetProperty("foods").GetArrayLength().ShouldBeGreaterThan(0);
        }

        restaurants.Select(r => r.GetProperty("id").GetString()).Distinct().Count().ShouldBe(3);
        doc.RootElement.GetProperty("cuisines").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public void The_catalog_seed_is_plain_ascii()
        => RepoFiles.Read(Seed).ShouldAllBe(c => c < 128);

    [Fact]
    public void The_seed_script_loads_the_catalog_seed_idempotently()
    {
        var script = RepoFiles.Read(Script);

        script.ShouldContain("catalog-dev.json");
        script.ShouldContain("catalog.restaurants");
        script.ShouldContain("ON CONFLICT");
    }
}
