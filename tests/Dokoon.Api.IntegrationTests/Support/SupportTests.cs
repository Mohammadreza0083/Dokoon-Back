using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.SharedKernel;

namespace Dokoon.Api.IntegrationTests.Support;

public sealed class SupportTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Only_the_requester_can_read_or_extend_a_ticket()
    {
        var ct = TestContext.Current.CancellationToken;
        using var owner = await fx.SignedInAsync();
        using var other = await fx.SignedInAsync();
        const string path = "/v1/support/tickets";
        using var missingKey = await owner.PostAsJsonAsync(path, new { reasonCode = "other", text = "No key" }, ct);
        missingKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        owner.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        var body = new { reasonCode = "other", text = "Help" };
        using var created = await owner.PostAsJsonAsync(path, body, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        using var replay = await owner.PostAsJsonAsync(path, body, ct);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        var page = await owner.GetFromJsonAsync<JsonElement>(path, ct);
        page.GetProperty("items").GetArrayLength().ShouldBe(1);
        var detail = $"{path}/{id}";
        using var missing = await other.GetAsync(detail, ct);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        other.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var denied = await other.PostAsJsonAsync($"{detail}/messages", new { text = "Other" }, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        owner.DefaultRequestHeaders.Remove("Idempotency-Key");
        owner.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var sent = await owner.PostAsJsonAsync($"{detail}/messages", new { text = "Update" }, ct);
        sent.StatusCode.ShouldBe(HttpStatusCode.Created);
        var result = await owner.GetFromJsonAsync<JsonElement>(detail, ct);
        result.GetProperty("messages").GetArrayLength().ShouldBe(2);
    }
}
