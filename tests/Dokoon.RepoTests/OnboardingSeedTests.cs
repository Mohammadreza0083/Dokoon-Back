using System.Text.Json;

namespace Dokoon.RepoTests;

public sealed class OnboardingSeedTests
{
    private const string File = "deploy/db/seed/onboarding-dev.json";

    [Fact]
    public void Every_phone_is_canonical_and_unique_across_partner_roles()
    {
        using var seed = Load();
        var all = Partners(seed.RootElement).Select(partner => partner.GetProperty("phone").GetString()!).ToArray();

        foreach (var role in new[] { "restaurants", "couriers", "fleets" })
            seed.RootElement.GetProperty(role).GetArrayLength().ShouldBeGreaterThan(0);
        seed.RootElement.GetProperty("fleets").EnumerateArray()
            .SelectMany(fleet => fleet.GetProperty("drivers").EnumerateArray()).ShouldNotBeEmpty();
        all.Distinct(StringComparer.Ordinal).Count().ShouldBe(all.Length);
        foreach (var phone in all) phone.ShouldMatch("^09[0-9]{9}$");
    }

    [Fact]
    public void All_bank_accounts_and_national_ids_pass_the_domain_checks()
    {
        using var seed = Load();
        var root = seed.RootElement;
        var restaurants = root.GetProperty("restaurants").EnumerateArray().ToArray();
        var couriers = root.GetProperty("couriers").EnumerateArray().ToArray();

        foreach (var partner in restaurants.Concat(couriers))
        {
            var registered = partner.GetProperty("status").GetString() != "new";
            partner.TryGetProperty("sheba", out _).ShouldBe(registered);
        }

        foreach (var courier in couriers)
        {
            var registered = courier.GetProperty("status").GetString() != "new";
            courier.TryGetProperty("nationalId", out _).ShouldBe(registered);
        }

        var partners = Partners(root).ToArray();
        foreach (var partner in partners.Where(row => row.TryGetProperty("sheba", out _)))
            Dokoon.SharedKernel.Sheba.Create(partner.GetProperty("sheba").GetString()!).IsSuccess.ShouldBeTrue();
        foreach (var partner in partners.Where(row => row.TryGetProperty("shebaChange", out _)))
            Dokoon.SharedKernel.Sheba.Create(partner.GetProperty("shebaChange").GetProperty("newSheba").GetString()!).IsSuccess.ShouldBeTrue();
        foreach (var partner in partners.Where(row => row.TryGetProperty("nationalId", out _)))
            Dokoon.SharedKernel.NationalId.Create(partner.GetProperty("nationalId").GetString()!).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Every_planned_partner_state_is_represented()
    {
        using var seed = Load();
        var root = seed.RootElement;

        Statuses(root.GetProperty("restaurants")).ShouldBe(["active", "needs_docs", "new", "pending", "rejected"], ignoreOrder: true);
        Statuses(root.GetProperty("couriers")).ShouldBe(["approved", "new", "pending", "rejected"], ignoreOrder: true);
        Statuses(root.GetProperty("fleets")).ShouldBe(["active", "suspended"], ignoreOrder: true);

        var restaurants = root.GetProperty("restaurants").EnumerateArray().ToArray();
        foreach (var suffix in new[] { "01", "02", "03" })
        {
            var active = restaurants.Single(row => row.GetProperty("phone").GetString() == "091200000" + suffix);
            active.GetProperty("status").GetString().ShouldBe("active");
            var rows = active.GetProperty("documents").EnumerateArray().ToArray();
            rows.Length.ShouldBe(2);
            rows.ShouldAllBe(doc => doc.GetProperty("status").GetString() == "approved");
        }

        var couriers = root.GetProperty("couriers").EnumerateArray().Where(row => row.GetProperty("status").GetString() == "approved").ToArray();
        couriers.Any(row => row.TryGetProperty("shebaChange", out var change) && change.GetProperty("status").GetString() == "pending").ShouldBeTrue();
        couriers.Any(row => row.GetProperty("documents").EnumerateArray().Any(doc =>
            doc.TryGetProperty("expiresInDays", out var expiry) && expiry.GetInt32() == 20)).ShouldBeTrue();
        couriers.Any(row => row.GetProperty("vehicleType").GetString() == "car" && row.GetProperty("documents").EnumerateArray().Any(doc =>
            doc.TryGetProperty("expiresInDays", out var expiry) && expiry.GetInt32() < 0)).ShouldBeTrue();

        var drivers = root.GetProperty("fleets").EnumerateArray().SelectMany(fleet => fleet.GetProperty("drivers").EnumerateArray()).ToArray();
        drivers.ShouldContain(driver => driver.GetProperty("active").GetBoolean());
        drivers.ShouldContain(driver => !driver.GetProperty("active").GetBoolean());
        drivers.All(driver => !driver.TryGetProperty("documents", out _) && !driver.TryGetProperty("sheba", out _)).ShouldBeTrue();
    }

    [Fact]
    public void The_seed_defines_the_planned_document_keys_and_stages()
    {
        using var seed = Load();
        var types = seed.RootElement.GetProperty("docTypes").EnumerateArray().ToArray();
        var registrationKeys = types.Where(row => row.GetProperty("required").GetBoolean() && row.GetProperty("stage").GetString() == "registration")
            .Select(row => row.GetProperty("key").GetString()).ToArray();

        registrationKeys.ShouldBe(["business-license", "owner-national-id-card", "national-id-card", "driving-license", "vehicle-card", "criminal-record"], ignoreOrder: true);
        var later = types.Single(type => type.GetProperty("key").GetString() == "health-permit");
        later.GetProperty("stage").GetString().ShouldBe("later");
        later.GetProperty("required").GetBoolean().ShouldBeFalse();
    }

    private static JsonDocument Load() => JsonDocument.Parse(RepoFiles.Read(File));

    private static IEnumerable<JsonElement> Partners(JsonElement root)
        => root.GetProperty("restaurants").EnumerateArray()
            .Concat(root.GetProperty("couriers").EnumerateArray())
            .Concat(root.GetProperty("fleets").EnumerateArray())
            .Concat(root.GetProperty("fleets").EnumerateArray().SelectMany(fleet => fleet.GetProperty("drivers").EnumerateArray()));

    private static IEnumerable<string?> Statuses(JsonElement rows)
        => rows.EnumerateArray().Select(row => row.GetProperty("status").GetString()).Distinct();
}
