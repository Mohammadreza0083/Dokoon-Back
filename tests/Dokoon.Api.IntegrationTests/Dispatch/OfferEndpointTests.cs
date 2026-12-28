using System.Net;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Dispatch.Domain;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using YamlDotNet.RepresentationModel;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class OfferEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly DispatchOfferTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_matches_the_Offer_contract_and_omits_customer_contact_details()
    {
        using var order = await _data.PrepareAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        await DispatchOfferTestData.ReadyAsync(order);

        var offer = await DispatchOfferTestData.WaitForOfferAsync(courier.Client);

        var schema = LoadSchema("Offer");
        AssertSchema(offer, schema);
        var properties = (YamlMappingNode)schema["properties"];
        // D-245 adds the optional wave number; the pinned courier contract predates it.
        offer.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)
            .ShouldBe(properties.Children.Keys.Select(key => key.ToString()).Union(["wave"]).Order(StringComparer.Ordinal));
        offer.GetProperty("wave").GetInt32().ShouldBe(1);
        AssertNoCustomerDetails(offer);
        offer.GetProperty("rest").GetString().ShouldBe(order.Checkout.Restaurant.Name);
    }

    [Fact]
    public async Task List_limits_live_offers_across_orders_to_the_wave_size_and_prefers_earliest_expiry()
    {
        using var first = await _data.PrepareAsync();
        using var second = await _data.PrepareAsync(first.Checkout);
        using var third = await _data.PrepareAsync(first.Checkout);
        using var courier = await _data.OnlineCourierAsync(first);

        foreach (var order in new[] { first, second, third })
        {
            await DispatchOfferTestData.ReadyAsync(order);
            await DispatchOfferTestData.EventuallyAsync(async () => await _data.OfferCountAsync(order.Id, courier.Id) == 1);
        }

        var all = await DispatchOfferTestData.ListAsync(courier.Client);
        all.Length.ShouldBe(3);

        await using var boundedApi = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<DispatchOptions>(options => options.WaveSize = 2)));
        using var boundedClient = DispatchOfferTestData.CopySession(boundedApi, courier.Client);
        var bounded = await DispatchOfferTestData.ListAsync(boundedClient);

        bounded.Select(offer => offer.GetProperty("id").GetGuid())
            .ShouldBe(all.Take(2).Select(offer => offer.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task Accept_returns_200_with_an_ActiveOrder_matching_the_contract()
    {
        using var order = await _data.PrepareAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        await DispatchOfferTestData.ReadyAsync(order);
        var offer = await DispatchOfferTestData.WaitForOfferAsync(courier.Client);

        using var response = await DispatchOfferTestData.AcceptAsync(courier.Client, offer.GetProperty("id").GetGuid());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var active = await OrderingTestData.JsonAsync(response, Ct);
        AssertSchema(active, LoadSchema("ActiveOrder"));
        active.GetProperty("id").GetGuid().ShouldBe(order.Id);
        active.GetProperty("no").GetInt32().ShouldBeGreaterThan(0);
        active.GetProperty("stage").GetString().ShouldBe("toRest");
        active.GetProperty("rest").GetString().ShouldBe(order.Checkout.Restaurant.Name);
        active.GetProperty("restAddress").GetString().ShouldNotBeNullOrWhiteSpace();
        active.GetProperty("restPhone").GetString().ShouldNotBeNullOrWhiteSpace();
        active.GetProperty("cust").GetString().ShouldBe("Sara");
        active.GetProperty("custAddress").GetString().ShouldBe(OrderingTestData.AddressText);
        active.GetProperty("custPhone").GetString().ShouldBe(OrderingTestData.RecipientPhone);
        active.GetProperty("cash").GetBoolean().ShouldBeTrue();
        active.GetProperty("due").GetInt64().ShouldBeGreaterThan(0L);
        active.GetProperty("earn").GetInt64().ShouldBeGreaterThan(0L);
        var item = active.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        item.GetProperty("id").GetGuid().ShouldNotBe(Guid.Empty);
        item.GetProperty("name").GetString().ShouldBe("Pizza");
        item.GetProperty("q").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Accepting_another_couriers_offer_returns_OFFER_UNAVAILABLE()
    {
        using var order = await _data.PrepareAsync();
        using var owner = await _data.OnlineCourierAsync(order);
        using var other = await _data.OnlineCourierAsync(order);
        await DispatchOfferTestData.ReadyAsync(order);
        var offer = await DispatchOfferTestData.WaitForOfferAsync(owner.Client);

        using var response = await DispatchOfferTestData.AcceptAsync(other.Client, offer.GetProperty("id").GetGuid());

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "OFFER_UNAVAILABLE", Ct);
        using var accepted = await DispatchOfferTestData.AcceptAsync(owner.Client, offer.GetProperty("id").GetGuid());
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Accepting_a_second_offer_with_an_active_job_returns_ALREADY_BUSY()
    {
        using var first = await _data.PrepareAsync();
        using var second = await _data.PrepareAsync(first.Checkout);
        using var courier = await _data.OnlineCourierAsync(first);
        await DispatchOfferTestData.ReadyAsync(first);
        var firstOffer = (await DispatchOfferTestData.WaitForOfferAsync(courier.Client)).GetProperty("id").GetGuid();
        await DispatchOfferTestData.ReadyAsync(second);
        Guid[] offerIds = [];
        await DispatchOfferTestData.EventuallyAsync(async () =>
        {
            offerIds = (await DispatchOfferTestData.ListAsync(courier.Client))
                .Select(offer => offer.GetProperty("id").GetGuid()).ToArray();
            return offerIds.Length == 2;
        });
        var secondOffer = offerIds.Single(id => id != firstOffer);
        using var accepted = await DispatchOfferTestData.AcceptAsync(courier.Client, firstOffer);
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await DispatchOfferTestData.AcceptAsync(courier.Client, secondOffer);

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "ALREADY_BUSY", Ct);
    }

    [Fact]
    public async Task Accept_after_suspension_returns_COURIER_NOT_ALLOWED()
    {
        using var order = await _data.PrepareAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        await DispatchOfferTestData.ReadyAsync(order);
        var offer = await DispatchOfferTestData.WaitForOfferAsync(courier.Client);
        await _data.SuspendAsync(courier.Id);

        using var response = await DispatchOfferTestData.AcceptAsync(courier.Client, offer.GetProperty("id").GetGuid());

        await OrderingTestData.ErrorAsync(response, HttpStatusCode.Forbidden, "COURIER_NOT_ALLOWED", Ct);
    }

    [Fact]
    public async Task Reject_returns_204_and_removes_the_offer_from_the_list()
    {
        using var order = await _data.PrepareAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        await DispatchOfferTestData.ReadyAsync(order);
        var offer = await DispatchOfferTestData.WaitForOfferAsync(courier.Client);
        var id = offer.GetProperty("id").GetGuid();

        using var rejected = await courier.Client.PostAsync($"{DispatchOfferTestData.OffersPath}/{id}/reject", null, Ct);

        rejected.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await DispatchOfferTestData.ListAsync(courier.Client)).ShouldBeEmpty();
    }

    [Fact]
    public async Task The_customer_sees_the_assigned_courier_after_accept()
    {
        using var order = await _data.PrepareAsync();
        using var courier = await _data.OnlineCourierAsync(order);
        await DispatchOfferTestData.ReadyAsync(order);
        var offer = await DispatchOfferTestData.WaitForOfferAsync(courier.Client);
        using var accepted = await DispatchOfferTestData.AcceptAsync(courier.Client, offer.GetProperty("id").GetGuid());
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonElement assignment = default;

        await DispatchOfferTestData.EventuallyAsync(async () =>
        {
            using var response = await order.Checkout.Customer.GetAsync($"/v1/orders/{order.Id}", Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var view = await OrderingTestData.JsonAsync(response, Ct);
            return view.TryGetProperty("courier", out assignment) && assignment.ValueKind == JsonValueKind.Object;
        });

        assignment.GetProperty("name").GetString().ShouldBe(DispatchOfferTestData.CourierName);
        assignment.GetProperty("phone").GetString().ShouldBe(courier.Phone);
    }

    internal static void AssertNoCustomerDetails(JsonElement offer)
    {
        offer.TryGetProperty("custPhone", out _).ShouldBeFalse();
        offer.TryGetProperty("custAddress", out _).ShouldBeFalse();
        offer.TryGetProperty("cust", out _).ShouldBeFalse();
        offer.GetRawText().ShouldNotContain(OrderingTestData.RecipientPhone);
        offer.GetRawText().ShouldNotContain(OrderingTestData.AddressText);
    }

    private static YamlMappingNode LoadSchema(string name)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Dokoon.slnx")))
            root = root.Parent ?? throw new DirectoryNotFoundException("Dokoon.slnx not found");
        using var source = File.OpenText(Path.Combine(root.FullName, "contracts", "courier.yaml"));
        var yaml = new YamlStream();
        yaml.Load(source);
        return (YamlMappingNode)yaml.Documents[0].RootNode["components"]["schemas"][name];
    }

    // Validate the OpenAPI keywords used by the pinned Offer and ActiveOrder schemas.
    private static void AssertSchema(JsonElement value, YamlMappingNode schema)
    {
        switch (schema["type"].ToString())
        {
            case "object":
                value.ValueKind.ShouldBe(JsonValueKind.Object);
                foreach (var (key, propertySchema) in (YamlMappingNode)schema["properties"])
                {
                    if (value.TryGetProperty(key.ToString(), out var property))
                        AssertSchema(property, (YamlMappingNode)propertySchema);
                }
                break;
            case "array":
                value.ValueKind.ShouldBe(JsonValueKind.Array);
                foreach (var item in value.EnumerateArray())
                    AssertSchema(item, (YamlMappingNode)schema["items"]);
                break;
            case "string":
                value.ValueKind.ShouldBe(JsonValueKind.String);
                if (schema.Children.TryGetValue("enum", out var choices))
                    ((YamlSequenceNode)choices).Select(choice => choice.ToString()).ShouldContain(value.GetString());
                if (schema.Children.TryGetValue("format", out var format))
                {
                    format.ToString().ShouldBe("date-time");
                    value.TryGetDateTimeOffset(out _).ShouldBeTrue();
                }
                break;
            case "integer":
                value.ValueKind.ShouldBe(JsonValueKind.Number);
                value.TryGetInt64(out _).ShouldBeTrue();
                break;
            case "number":
                value.ValueKind.ShouldBe(JsonValueKind.Number);
                break;
            case "boolean":
                value.ValueKind.ShouldBeOneOf(JsonValueKind.True, JsonValueKind.False);
                break;
            default:
                throw new NotSupportedException($"Unsupported courier contract type {schema["type"]}.");
        }
    }
}
