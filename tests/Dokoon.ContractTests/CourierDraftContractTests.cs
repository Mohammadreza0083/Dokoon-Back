using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using YamlDotNet.Serialization;

namespace Dokoon.ContractTests;

public sealed class CourierDraftContractTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task A_nonempty_history_response_matches_the_draft_CourierHistoryPage_schema()
    {
        var ct = TestContext.Current.CancellationToken;
        var schema = LoadHistorySchema();

        var phone = ApiStackFixture.NewPhone();
        var (session, _) = await new OnboardingTestData(fx).CourierSignInAsync(phone, ct);
        using var courier = session;
        var courierId = await new CatalogTestData(fx).UserIdOfAsync(phone, ct);
        var checkout = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        using var placed = await OrderingTestData.PlaceAsync(customer, checkout.Draft(), ct);
        placed.EnsureSuccessStatusCode();
        var orderId = (await OrderingTestData.JsonAsync(placed, ct)).GetProperty("order").GetProperty("id").GetGuid();

        await using var scope = fx.Api.Services.CreateAsyncScope();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var db = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
        var cashCollected = 52_000L;
        var job = DeliveryJob.Open(orderId, true, cashCollected, 12_000L, now);
        job.MirrorOrderStatus("READY");
        var offer = job.StartWave([courierId], now, TimeSpan.FromMinutes(3)).Single();
        job.Accept(offer.Id, courierId, now.AddSeconds(1)).IsSuccess.ShouldBeTrue();
        Guid[] checklist = [Ids.New()];
        job.Advance(DeliveryStage.Pickup, [], checklist, "READY", now.AddSeconds(2)).IsSuccess.ShouldBeTrue();
        job.Advance(DeliveryStage.ToCust, checklist, checklist, "READY", now.AddSeconds(3)).IsSuccess.ShouldBeTrue();
        job.Advance(DeliveryStage.Handover, [], checklist, "ON_THE_WAY", now.AddSeconds(4)).IsSuccess.ShouldBeTrue();
        job.Deliver(courierId, cashCollected, now.AddSeconds(5)).IsSuccess.ShouldBeTrue();
        // Keep the HTTP response real while setting up its finished job directly.
        db.Set<DeliveryJob>().Add(job);
        await db.SaveChangesAsync(ct);

        using var response = await courier.GetAsync("/v1/c/orders/history", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync(ct);
        using var instance = JsonDocument.Parse(body);
        instance.RootElement.GetProperty("items").GetArrayLength().ShouldBe(1);

        var options = new EvaluationOptions { OutputFormat = OutputFormat.List };
        schema.Evaluate(instance.RootElement, options).IsValid.ShouldBeTrue(body);

        var malformed = JsonNode.Parse(body).ShouldNotBeNull();
        malformed["items"]![0]!["earn"] = "not an integer";
        using var invalidInstance = JsonDocument.Parse(malformed.ToJsonString());
        schema.Evaluate(invalidInstance.RootElement, options).IsValid.ShouldBeFalse();
    }

    private static JsonSchema LoadHistorySchema()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Dokoon.slnx")))
            root = root.Parent;

        var directory = root?.FullName ?? throw new DirectoryNotFoundException("Dokoon.slnx not found");
        var path = Path.Combine(directory, "docs", "contracts", "dokoon-courier-additions.draft.yaml");
        File.Exists(path).ShouldBeTrue("The courier contract draft is a required E7 deliverable.");
        using var reader = File.OpenText(path);
        var yaml = new DeserializerBuilder().WithDuplicateKeyChecking().WithAttemptingUnquotedStringTypeDeserialization()
            .Build().Deserialize<object>(reader);
        var json = new SerializerBuilder().JsonCompatible().Build().Serialize(yaml);
        var document = JsonNode.Parse(json).ShouldNotBeNull();
        var schemas = (document["components"]?["schemas"]).ShouldNotBeNull().AsObject();
        schemas.ContainsKey("CourierHistoryPage").ShouldBeTrue();

        foreach (var (_, schema) in schemas)
            NormalizeSchema(schema);

        var definitions = schemas.ToJsonString().Replace("#/components/schemas/", "#/$defs/", StringComparison.Ordinal);
        var wrapper = new JsonObject
        {
            ["$schema"] = "https://json-schema.org/draft/2020-12/schema",
            ["$ref"] = "#/$defs/CourierHistoryPage",
            ["$defs"] = JsonNode.Parse(definitions),
        };
        return JsonSchema.FromText(wrapper.ToJsonString(), new BuildOptions { SchemaRegistry = new SchemaRegistry() });
    }

    private static void NormalizeSchema(JsonNode? node)
    {
        if (node is not JsonObject schema)
            return;

        schema.Remove("example");
        if (schema["nullable"] is JsonValue nullable && nullable.GetValueKind() == JsonValueKind.True
            && schema["type"] is JsonValue type)
        {
            schema["type"] = new JsonArray(type.DeepClone(), JsonValue.Create("null"));
        }

        schema.Remove("nullable");
        if (schema["properties"] is JsonObject properties)
        {
            foreach (var (_, property) in properties)
                NormalizeSchema(property);
        }

        NormalizeSchema(schema["items"]);
    }
}
