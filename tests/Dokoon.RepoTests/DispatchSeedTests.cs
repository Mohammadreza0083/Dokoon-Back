using System.Text.Json;

namespace Dokoon.RepoTests;

public sealed class DispatchSeedTests
{
    [Fact]
    public void Dispatch_seed_contains_online_approved_couriers_and_two_completed_deliveries()
    {
        using var onboarding = JsonDocument.Parse(RepoFiles.Read("deploy/db/seed/onboarding-dev.json"));
        var path = Path.Combine(RepoFiles.Root, "deploy", "db", "seed", "dispatch-dev.json");
        File.Exists(path).ShouldBeTrue("The Dispatch development seed is a required E7 deliverable.");
        using var dispatch = JsonDocument.Parse(File.ReadAllText(path));
        var approvedPhones = onboarding.RootElement.GetProperty("couriers").EnumerateArray()
            .Where(courier => courier.GetProperty("status").GetString() == "approved")
            .Select(courier => courier.GetProperty("phone").GetString()).ToHashSet(StringComparer.Ordinal);

        var couriers = dispatch.RootElement.GetProperty("couriers").EnumerateArray().ToArray();
        var onlineCouriers = couriers.Where(courier => courier.GetProperty("online").GetBoolean())
            .Select(courier => courier.GetProperty("phone").GetString()).Distinct(StringComparer.Ordinal);
        onlineCouriers.Count().ShouldBeGreaterThan(1);
        foreach (var courier in couriers)
            approvedPhones.ShouldContain(courier.GetProperty("phone").GetString());

        var completed = dispatch.RootElement.GetProperty("deliveries").EnumerateArray()
            .Where(delivery => delivery.GetProperty("status").GetString() == "delivered").ToArray();
        completed.Length.ShouldBe(2);
        foreach (var delivery in completed)
            approvedPhones.ShouldContain(delivery.GetProperty("courierPhone").GetString());
    }
}
