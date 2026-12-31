using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Support;

public sealed class AdminInboxTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Settings_are_readable_by_city_admins_but_require_global_scope_and_a_valid_confirmation_to_save()
    {
        const string path = "/v1/admin/support/settings";
        var ct = TestContext.Current.CancellationToken;
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "support.manage");
        using var original = admin;
        await using var globalApp = fx.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.AddSingleton<IAdminCityScope>(new GlobalAssignment());
            s.AddSingleton<IAdminRiskConfirmation>(new ConfirmSettings());
        }));
        await using var cityApp = fx.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton<IAdminCityScope>(new Assignment(Ids.New()))));
        var clientOptions = new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") };
        using var global = globalApp.CreateClient(clientOptions);
        using var city = cityApp.CreateClient(clientOptions);
        global.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        city.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        city.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());

        var initial = await city.GetFromJsonAsync<JsonElement>(path, ct);
        var reasons = await city.GetFromJsonAsync<JsonElement>("/v1/admin/support/reasons", ct);
        reasons.GetProperty("reasons").GetProperty("COURIER").GetArrayLength().ShouldBeGreaterThan(0);
        var settings = new
        {
            phone = "0215550100",
            restaurantPriorityPhone = (string?)null,
            workingHours = (object?)null,
            activeOrderGraceMinutes = 15,
            attachments = initial.GetProperty("attachments"),
            reasons = initial.GetProperty("reasons"),
            reason = "Update the support contact",
            password = "fixture-confirmation",
        };
        using var denied = await city.PutAsJsonAsync(path, settings, ct);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        global.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var saved = await global.PutAsJsonAsync(path, settings, ct);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var current = await city.GetFromJsonAsync<JsonElement>(path, ct);
        current.GetProperty("phone").GetString().ShouldBe(settings.phone);
        await using var db = Dokoon.Modules.Support.Infrastructure.SupportDbContext.Create(fx.AppConnection);
        (await db.Revisions.CountAsync(revision => revision.Reason == settings.reason, ct)).ShouldBe(1);
    }

    [Fact]
    public async Task City_inbox_returns_an_allowed_order_summary_without_recipient_contact_details()
    {
        var ct = TestContext.Current.CancellationToken;
        var checkout = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var order = await PersistedOrderTestData.SeedAsync(fx, checkout, OrderStatus.Placed, TimeProvider.System.GetUtcNow(), ct,
            publishEvents: false);
        customer.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var created = await customer.PostAsJsonAsync("/v1/support/tickets", new { text = "Order help", reasonCode = "late", orderId = order.Id }, ct);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "support.manage");
        using var original = admin;
        await using var app = fx.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton<IAdminCityScope>(new Assignment(checkout.City.CityId))));
        using var scoped = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        scoped.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;

        var list = await scoped.GetFromJsonAsync<JsonElement>($"/v1/admin/support/tickets?cityId={Ids.New()}&q={order.Number}", ct);
        list.GetProperty("total").GetInt32().ShouldBe(1);
        list.GetProperty("items")[0].GetProperty("id").GetGuid().ShouldBe(id);
        var detail = await scoped.GetFromJsonAsync<JsonElement>($"/v1/admin/support/tickets/{id}", ct);
        detail.GetProperty("cityId").GetGuid().ShouldBe(checkout.City.CityId);
        var summary = detail.GetProperty("order");
        summary.GetProperty("number").GetString().ShouldBe(order.Number);
        summary.GetProperty("fulfillmentType").GetString().ShouldBe("DELIVERY");
        summary.GetProperty("payMethod").GetString().ShouldBe("cash");
        summary.GetProperty("total").GetInt64().ShouldBe(order.Total);
        summary.GetProperty("restaurantName").GetString().ShouldBe(checkout.Restaurant.Name);
        summary.GetRawText().ShouldNotContain(OrderingTestData.AddressText);
        summary.GetRawText().ShouldNotContain(OrderingTestData.RecipientPhone);
    }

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
        detail.GetProperty("reasonLabel").GetString().ShouldBe("\u0633\u0627\u06CC\u0631");
        detail.GetProperty("updatedAt").GetDateTimeOffset().ShouldBe(detail.GetProperty("createdAt").GetDateTimeOffset());
        var number = detail.GetProperty("number").GetString();
        var listing = await scoped.GetFromJsonAsync<JsonElement>($"/v1/admin/support/tickets?q={number}", ct);
        listing.GetProperty("total").GetInt32().ShouldBe(1);
        listing.GetRawText().ShouldNotContain("Help");
        await using var cityApp = fx.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.AddSingleton<IAdminCityScope>(new Assignment(Ids.New()))));
        using var city = cityApp.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        city.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        using var cityDenied = await city.GetAsync(path, ct);
        cityDenied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await cityDenied.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString().ShouldBe("FORBIDDEN_CITY");

        using var note = await scoped.PostAsJsonAsync($"{path}/notes", new { text = "Internal only" }, ct);
        note.StatusCode.ShouldBe(HttpStatusCode.Created);
        scoped.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var reply = await scoped.PostAsJsonAsync($"{path}/messages", new { text = "Response" }, ct);
        reply.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var replay = await scoped.PostAsJsonAsync($"{path}/messages", new { text = "Response" }, ct);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        var thread = await customer.GetFromJsonAsync<JsonElement>($"/v1/support/tickets/{id}", ct);
        thread.GetProperty("status").GetString().ShouldBe("ANSWERED");
        thread.GetProperty("messages").GetArrayLength().ShouldBe(2);
        thread.GetRawText().ShouldNotContain("Internal only");
        using var archived = await scoped.PostAsJsonAsync($"{path}/archive", new { archived = true }, ct);
        archived.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var archivedList = await scoped.GetFromJsonAsync<JsonElement>($"/v1/admin/support/tickets?archived=true&q={number}", ct);
        archivedList.GetProperty("total").GetInt32().ShouldBe(1);
        using var followUp = await customer.PostAsJsonAsync($"/v1/support/tickets/{id}/messages", new { text = "Follow-up" }, ct);
        followUp.StatusCode.ShouldBe(HttpStatusCode.Created);
        var reopened = await scoped.GetFromJsonAsync<JsonElement>(path, ct);
        reopened.GetProperty("archived").GetBoolean().ShouldBeFalse();
        reopened.GetProperty("status").GetString().ShouldBe("IN_REVIEW");
        await using var db = NotificationsDbContext.Create(fx.AppConnection);
        for (var attempt = 0; attempt < 80 && !await db.Notifications.AnyAsync(n => n.TargetId == id, ct); attempt++)
            await Task.Delay(250, ct);
        (await db.Notifications.CountAsync(n => n.TargetId == id && n.TargetScreen == "ticket", ct)).ShouldBe(1);
    }

    private sealed class Assignment(Guid cityId) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new(cityId));
    }

    private sealed class ConfirmSettings : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(password == "fixture-confirmation" ? Result.Success() : Result.Failure(CommonErrors.Forbidden));
    }

    private sealed class GlobalAssignment : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new(null));
    }
}
