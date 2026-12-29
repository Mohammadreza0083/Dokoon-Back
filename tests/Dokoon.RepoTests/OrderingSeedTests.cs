using System.Text.Json;

namespace Dokoon.RepoTests;

public sealed class OrderingSeedTests
{
    private const string Seed = "deploy/db/seed/ordering-dev.json";

    [Fact]
    public void Seed_contains_all_e6_states_for_catalog_restaurants()
    {
        using var ordering = JsonDocument.Parse(RepoFiles.Read(Seed));
        using var catalog = JsonDocument.Parse(RepoFiles.Read("deploy/db/seed/catalog-dev.json"));
        var restaurantIds = catalog.RootElement.GetProperty("restaurants").EnumerateArray()
            .Select(restaurant => restaurant.GetProperty("id").GetGuid()).ToHashSet();
        var orders = ordering.RootElement.GetProperty("orders").EnumerateArray().ToArray();

        orders.Select(order => order.GetProperty("status").GetString()).Distinct().ShouldBe(
            ["PLACED", "PREPARING", "READY", "ON_THE_WAY", "DELIVERED", "REJECTED", "EXPIRED", "CANCELED_BY_CUSTOMER"],
            ignoreOrder: true);
        foreach (var order in orders)
        {
            restaurantIds.ShouldContain(order.GetProperty("restaurantId").GetGuid());
            order.GetProperty("events").GetArrayLength().ShouldBeGreaterThan(0);
            if (order.GetProperty("status").GetString() == "PLACED")
            {
                order.GetProperty("acceptDeadlineOffsetMinutes").GetInt32().ShouldBeGreaterThan(1440);
                order.TryGetProperty("acceptDeadline", out _).ShouldBeFalse();
            }
        }
    }

    [Fact]
    public void Seed_and_loader_are_ascii_and_load_order_events_idempotently()
    {
        RepoFiles.Read(Seed).ShouldAllBe(c => c < 128);
        var script = RepoFiles.Read("scripts/seed-dev.sh");
        script.ShouldContain("ordering-dev.json");
        script.ShouldContain("ordering.orders");
        // FROM and TO are reserved words in PostgreSQL.
        script.ShouldContain("ordering.order_events (id, order_id, \"from\", \"to\", actor");
        script.ShouldContain("acceptDeadlineOffsetMinutes");
        script.ShouldContain("ON CONFLICT");
    }
}
