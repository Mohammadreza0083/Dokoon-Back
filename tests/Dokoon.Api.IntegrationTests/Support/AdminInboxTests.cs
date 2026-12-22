using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Support;

public sealed class AdminInboxTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Notes_are_private_and_only_replies_notify_the_requester()
    {
        var ct = TestContext.Current.CancellationToken;
        using var customer = await fx.SignedInAsync();
        customer.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var created = await customer.PostAsJsonAsync("/v1/support/tickets", new { text = "Help", reasonCode = "other" }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var path = $"/v1/admin/support/tickets/{id}";
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "support.manage");
        using var original = admin;
        using var denied = await original.GetAsync(path, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await using var app = fx.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton<IAdminCityScope>(new GlobalAssignment())));
        using var scoped = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        scoped.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        var detail = await scoped.GetFromJsonAsync<JsonElement>(path, ct);
        detail.GetProperty("status").GetString().ShouldBe("IN_REVIEW");
        using var note = await scoped.PostAsJsonAsync($"{path}/notes", new { text = "Internal only" }, ct);
        note.StatusCode.ShouldBe(HttpStatusCode.Created);
        scoped.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var reply = await scoped.PostAsJsonAsync($"{path}/messages", new { text = "Response" }, ct);
        reply.StatusCode.ShouldBe(HttpStatusCode.Created);
        var thread = await customer.GetFromJsonAsync<JsonElement>($"/v1/support/tickets/{id}", ct);
        thread.GetProperty("status").GetString().ShouldBe("ANSWERED");
        thread.GetProperty("messages").GetArrayLength().ShouldBe(2);
        thread.GetRawText().ShouldNotContain("Internal only");
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        for (var attempt = 0; attempt < 80 && !await db.Notifications.AnyAsync(n => n.TargetId == id, ct); attempt++)
            await Task.Delay(250, ct);
        (await db.Notifications.CountAsync(n => n.TargetId == id && n.TargetScreen == "ticket", ct)).ShouldBe(1);
    }

    private sealed class GlobalAssignment : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new(null));
    }
}
