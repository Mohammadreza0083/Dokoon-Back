using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Support.Application;
using Dokoon.Modules.Support.Domain;
using Dokoon.Modules.Support.Infrastructure;
using Dokoon.SharedKernel;

namespace Dokoon.Api.IntegrationTests.Support;

public sealed class CancelRequestTicketTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Code = "cancel_request";
    private const string Label = "\u062F\u0631\u062E\u0648\u0627\u0633\u062A \u0644\u063A\u0648 \u0633\u0641\u0627\u0631\u0634";
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 9, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Customers_can_open_a_cancel_request_only_for_their_order()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var order = await PersistedOrderTestData.SeedAsync(fx, checkout, OrderStatus.Preparing,
            TimeProvider.System.GetUtcNow(), Ct, publishEvents: false);

        var reasons = await customer.GetFromJsonAsync<JsonElement>("/v1/support/reasons", Ct);
        var reason = reasons.EnumerateArray().Where(row => row.GetProperty("code").GetString() == Code).ShouldHaveSingleItem();
        reason.GetProperty("label").GetString().ShouldBe(Label);
        reason.GetProperty("orderRequired").GetBoolean().ShouldBeTrue();

        using var withoutOrder = await CreateAsync(customer, null);
        withoutOrder.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await OrderingTestData.JsonAsync(withoutOrder, Ct)).GetProperty("details").GetProperty("fields")
            .TryGetProperty("reasonCode", out _).ShouldBeTrue();
        using var created = await CreateAsync(customer, order.Id);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var ticket = await OrderingTestData.JsonAsync(created, Ct);
        ticket.GetProperty("reasonCode").GetString().ShouldBe(Code);
        ticket.GetProperty("orderId").GetGuid().ShouldBe(order.Id);
    }

    [Fact]
    public async Task A_reason_list_saved_before_this_reason_still_offers_it_and_keeps_it_tied_to_an_order()
    {
        await using var db = SupportDbContext.Create(fx.AppConnection);
        var store = new SupportSettingsStore(db, TimeProvider.System);
        var old = SupportOptions.Defaults();
        old.Reasons["CUSTOMER"] = [new("other", "Other")];
        await store.SaveAsync(Ids.New(), "Saved by an older panel", old, Ct);
        var merged = (await store.ReadAsync(Ct)).Reasons["CUSTOMER"];
        merged.Select(row => row.Code).ShouldBe([Code, "other"]);
        merged[0].OrderRequired.ShouldBeTrue();

        old.Reasons["CUSTOMER"] = [new("other", "Other"), new(Code, "Renamed", OrderRequired: false, Active: false)];
        await store.SaveAsync(Ids.New(), "Renamed and switched off", old, Ct);
        var own = (await store.ReadAsync(Ct)).Reasons["CUSTOMER"].Where(row => row.Code == Code).ShouldHaveSingleItem();
        own.ShouldBe(new ReasonDto(Code, "Renamed", OrderRequired: true, Active: false));

        await store.SaveAsync(Ids.New(), "Restore the defaults", SupportOptions.Defaults(), Ct);
    }

    [Fact]
    public async Task Unanswered_cancel_requests_lead_the_support_queue_on_every_page()
    {
        var city = Ids.New();
        var cancelOld = Row(city, Code, active: true, minutes: 0);
        var cancelNew = Row(city, Code, active: true, minutes: 5);
        var late = Row(city, "late", active: true, minutes: 60);
        var other = Row(city, "other", active: false, minutes: 90);
        var answered = Row(city, Code, active: true, minutes: 30);
        answered.Reply();
        var partner = Row(city, Code, active: false, minutes: 95, role: "RESTAURANT");
        await using (var seed = SupportDbContext.Create(fx.AppConnection))
        {
            seed.Tickets.AddRange(late, cancelOld, other, answered, cancelNew, partner);
            await seed.SaveChangesAsync(Ct);
        }

        await using var db = SupportDbContext.Create(fx.AppConnection);
        var inbox = new AdminInbox(db);
        var seen = new List<Guid>();
        for (var page = 1; page <= 3; page++)
        {
            var result = await inbox.ListAsync(new InboxQuery(Ids.New(), city, null, null, null, null, false, page, 2), city, Ct);
            result.Total.ShouldBe(6);
            seen.AddRange(result.Items.Select(item => item.Ticket.Id));
        }

        seen.ShouldBe([cancelNew.Id, cancelOld.Id, late.Id, answered.Id, partner.Id, other.Id]);
    }

    private static Ticket Row(Guid city, string reason, bool active, int minutes, string role = "CUSTOMER")
    {
        var ticket = new Ticket
        {
            CityId = city,
            OwnerId = Ids.New(),
            Role = role,
            ReasonCode = reason,
            ActiveOrder = active,
            CreatedAt = Now.AddMinutes(minutes),
        };
        ticket.Messages.Add(new(Ids.New(), ticket.Id, "me", "Help", ticket.CreatedAt));
        return ticket;
    }

    private static async Task<HttpResponseMessage> CreateAsync(HttpClient customer, Guid? orderId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/support/tickets")
        {
            Content = JsonContent.Create(new { reasonCode = Code, text = "Please cancel", orderId }),
        };
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        return await customer.SendAsync(request, Ct);
    }
}
