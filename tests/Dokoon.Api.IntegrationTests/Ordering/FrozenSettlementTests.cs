using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Domain.Finance;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Finance.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class FrozenSettlementTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Finance_exports_match_scoped_statement_and_commission_reads_and_audit_only_served_tables()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        await MoveToClosedPeriodAsync(await CompleteCashOrderAsync(data, ct), ct);
        var (signedIn, adminId) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var identity = signedIn;
        using var host = fx.CreatePaymentApi(configureServices: services =>
        {
            services.AddSingleton<IAdminCityScope>(new Scope(data.Restaurant.CityId));
            services.AddSingleton<IAdminRiskConfirmation, AuthorizedTestConfirmation>();
        });
        using var admin = host.Client();
        admin.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
        admin.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var frozen = await admin.PostAsJsonAsync($"/v1/admin/settlements/restaurants/{data.Restaurant.Id}/finalize",
            new { cityId = data.Restaurant.CityId, reason = "Confirm the closed order set", password = "synthetic fixture value" }, ct);
        frozen.EnsureSuccessStatusCode();
        var statement = await OrderingTestData.JsonAsync(frozen, ct);

        const string export = "/v1/admin/exports";
        using var anonymous = host.Client();
        using var unauthenticated = await anonymous.GetAsync($"{export}/settlements-restaurant", ct);
        unauthenticated.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var invalid = await admin.GetAsync($"{export}/commission", ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var restaurant = await admin.GetFromJsonAsync<JsonElement>(
            $"{export}/settlements-restaurant?cityId={Ids.New()}&q={Uri.EscapeDataString(statement.GetProperty("name").GetString()!)}&filters%5Bstatus%5D=PENDING", ct);
        restaurant.GetProperty("rows").EnumerateArray().ShouldHaveSingleItem()
            .EnumerateArray().ElementAt(4).GetInt64().ShouldBe(statement.GetProperty("net").GetInt64());
        restaurant.GetProperty("rows")[0][7].ValueKind.ShouldBe(JsonValueKind.Null);
        restaurant.GetProperty("truncated").GetBoolean().ShouldBeFalse();

        var now = DateTime.UtcNow;
        var from = now.AddDays(-13).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var to = now.AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var report = await admin.GetFromJsonAsync<JsonElement>(
            $"/v1/admin/reports/commission?from={from}&to={to}&restaurantId={data.Restaurant.Id}", ct);
        var commission = await admin.GetFromJsonAsync<JsonElement>(
            $"{export}/commission?filters%5Bfrom%5D={from}&filters%5Bto%5D={to}&filters%5BrestaurantId%5D={data.Restaurant.Id}", ct);
        var reportRow = report.GetProperty("rows").EnumerateArray().ShouldHaveSingleItem();
        var exportRow = commission.GetProperty("rows").EnumerateArray().ShouldHaveSingleItem();
        exportRow[1].GetInt32().ShouldBe(reportRow.GetProperty("orders").GetInt32());
        exportRow[2].GetInt64().ShouldBe(reportRow.GetProperty("grossTotal").GetInt64());
        exportRow[3].GetInt64().ShouldBe(reportRow.GetProperty("commission").GetInt64());
        exportRow[3].GetInt64().ShouldBe(statement.GetProperty("commission").GetInt64());

        await using var db = IdentityDbContext.Create(fx.AppConnection);
        var phone = await db.AdminUsers.Where(row => row.Id == adminId).Select(row => row.Phone).SingleAsync(ct);
        var userId = await db.Users.Where(row => row.Phone == phone).Select(row => row.Id).SingleAsync(ct);
        var audits = await db.AuditEntries.AsNoTracking().Where(row => row.ActorId == userId && row.Action == "export.served").ToArrayAsync(ct);
        audits.Select(row => row.TargetId).Order().ShouldBe(["commission", "settlements-restaurant"]);
        foreach (var audit in audits)
        {
            audit.TargetType.ShouldBe("list");
            var details = JsonSerializer.Deserialize<JsonElement>(audit.Details!);
            details.GetProperty("CityId").GetGuid().ShouldBe(data.Restaurant.CityId);
            details.GetProperty("ReportedRows").GetInt32().ShouldBe(1);
        }
    }

    [Fact]
    public async Task Restaurant_statement_is_immutable_after_new_orders_and_cannot_be_paid_twice()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        await MoveToClosedPeriodAsync(await CompleteCashOrderAsync(data, ct), ct);
        var (signedIn, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var identity = signedIn;
        using var host = fx.CreatePaymentApi(configureServices: services =>
        {
            services.AddSingleton<IAdminCityScope>(new Scope(data.Restaurant.CityId));
            services.AddSingleton<IAdminRiskConfirmation, AuthorizedTestConfirmation>();
        });
        using var admin = host.Client();
        admin.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
        admin.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        var finalize = $"/v1/admin/settlements/restaurants/{data.Restaurant.Id}/finalize";
        using var frozen = await admin.PostAsJsonAsync(finalize,
            new { cityId = data.Restaurant.CityId, reason = "Confirm the closed order set", password = "synthetic fixture value" }, ct);
        frozen.EnsureSuccessStatusCode();
        var statement = await OrderingTestData.JsonAsync(frozen, ct);
        var id = statement.GetProperty("id").GetGuid();
        statement.GetProperty("orderCount").GetInt32().ShouldBe(1);
        var original = statement.GetProperty("net").GetInt64();
        original.ShouldBeGreaterThan(0);

        await CompleteCashOrderAsync(data, ct);
        var payoutPath = $"/v1/admin/settlements/{id}/payout";
        var input = new { reason = "Bank transfer verified", password = "synthetic fixture value" };
        admin.DefaultRequestHeaders.Remove("Idempotency-Key");
        admin.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var payout = await admin.PostAsJsonAsync(payoutPath, input, ct);
        await OrderingTestData.ErrorAsync(payout, HttpStatusCode.Conflict, "PAYOUT_ACCOUNT_UNAVAILABLE", ct);
        await VerifyAccountAsync(PayoutBeneficiaryKind.Restaurant, data.Restaurant.Id, ct);
        admin.DefaultRequestHeaders.Remove("Idempotency-Key");
        admin.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var verified = await admin.PostAsJsonAsync(payoutPath, input, ct);
        verified.EnsureSuccessStatusCode();
        var paid = await OrderingTestData.JsonAsync(verified, ct);
        paid.GetProperty("holderName").GetString().ShouldBe("Checked Holder");
        paid.GetProperty("bankCopyBlockedReason").ValueKind.ShouldBe(JsonValueKind.Null);
        paid.GetProperty("net").GetInt64().ShouldBe(original);
        paid.GetProperty("status").GetString().ShouldBe("PAID");

        using var replay = await admin.PostAsJsonAsync(payoutPath, input, ct);
        replay.EnsureSuccessStatusCode();
        (await OrderingTestData.JsonAsync(replay, ct)).GetProperty("net").GetInt64().ShouldBe(original);
        admin.DefaultRequestHeaders.Remove("Idempotency-Key");
        admin.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var repeat = await admin.PostAsJsonAsync(payoutPath, input, ct);
        await OrderingTestData.ErrorAsync(repeat, HttpStatusCode.Conflict, "ALREADY_RECORDED", ct);
        var restaurantStatement = await manager.GetFromJsonAsync<JsonElement>($"/v1/r/settlements/{id}", ct);
        restaurantStatement.GetProperty("net").GetInt64().ShouldBe(original);
        restaurantStatement.GetProperty("status").GetString().ShouldBe("paid");
    }


    [Theory]
    [InlineData("restaurant")]
    [InlineData("courier")]
    [InlineData("fleet")]
    public async Task High_payout_needs_two_admins_and_replay_and_concurrent_confirms_record_once(string kind)
    {
        var ct = TestContext.Current.CancellationToken;
        var city = Ids.New();
        var frozenBy = Ids.New();
        var now = fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow().AddDays(-1);
        Guid statementId;
        if (kind == "restaurant")
        {
            await using var db = FinanceDbContext.Create(fx.AppConnection);
            var statement = FrozenRestaurantStatement.Freeze(Ids.New(), city, "Synthetic restaurant", frozenBy, now,
                "Period approved", [new FrozenOrder(Ids.New(), 50_000_000, 0, 50_000_000, 0, 0, 0)], 0);
            statement.UsePayoutAccount(await VerifyAccountAsync(PayoutBeneficiaryKind.Restaurant, statement.RestaurantId, ct));
            statementId = statement.Id;
            db.Statements.Add(statement);
            await db.SaveChangesAsync(ct);
        }
        else
        {
            await using var scope = fx.Api.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
            var statement = CourierSettlement.Freeze(Ids.New(), kind == "fleet", city, SettlementPeriod.At(now),
                frozenBy, now, "Period approved", [new CourierStatementLine(Ids.New(), 50_000_000, 0)]).Value;
            statement.UsePayoutAccount(await VerifyAccountAsync(kind == "fleet" ? PayoutBeneficiaryKind.Fleet : PayoutBeneficiaryKind.Courier,
                statement.BeneficiaryId, ct));
            statementId = statement.Id;
            db.CourierSettlements.Add(statement);
            await db.SaveChangesAsync(ct);
        }

        var (identity1, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var signed1 = identity1;
        var (identity2, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var signed2 = identity2;
        var (identity3, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var signed3 = identity3;
        using var host = fx.CreatePaymentApi(configureServices: services =>
        {
            services.AddSingleton<IAdminCityScope>(new Scope(city));
            services.AddSingleton<IAdminRiskConfirmation, AuthorizedTestConfirmation>();
        });
        using var first = host.Client();
        using var second = host.Client();
        using var third = host.Client();
        first.DefaultRequestHeaders.Authorization = signed1.DefaultRequestHeaders.Authorization;
        second.DefaultRequestHeaders.Authorization = signed2.DefaultRequestHeaders.Authorization;
        third.DefaultRequestHeaders.Authorization = signed3.DefaultRequestHeaders.Authorization;
        foreach (var client in new[] { first, second, third })
        {
            client.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        }

        var path = $"/v1/admin/settlements/{statementId}/payout";
        var payload = new { reason = "Bank transfer verified", password = "synthetic fixture value" };
        using var requested = await first.PostAsJsonAsync(path, payload, ct);
        requested.EnsureSuccessStatusCode();
        var pending = await OrderingTestData.JsonAsync(requested, ct);
        pending.GetProperty("status").GetString().ShouldBe("PENDING");
        pending.GetProperty("requiresSecondApproval").GetBoolean().ShouldBeTrue();
        pending.GetProperty("firstApprovedAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
        using var replay = await first.PostAsJsonAsync(path, payload, ct);
        replay.EnsureSuccessStatusCode();
        (await OrderingTestData.JsonAsync(replay, ct)).GetProperty("status").GetString().ShouldBe("PENDING");
        first.DefaultRequestHeaders.Remove("Idempotency-Key");
        first.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        using var duplicate = await first.PostAsJsonAsync(path, payload, ct);
        await OrderingTestData.ErrorAsync(duplicate, HttpStatusCode.Conflict, "SECOND_APPROVER_REQUIRED", ct);

        var concurrent = await Task.WhenAll(second.PostAsJsonAsync(path, payload, ct), third.PostAsJsonAsync(path, payload, ct));
        using var attempt2 = concurrent[0];
        using var attempt3 = concurrent[1];
        var paid = concurrent.Where(response => response.IsSuccessStatusCode).ToArray();
        paid.Length.ShouldBe(kind == "restaurant" ? 1 : 2);
        foreach (var success in paid)
        {
            var body = await OrderingTestData.JsonAsync(success, ct);
            body.GetProperty("status").GetString().ShouldBe("PAID");
            body.GetProperty("net").GetInt64().ShouldBe(50_000_000);
            body.GetProperty("requiresSecondApproval").GetBoolean().ShouldBeFalse();
        }

        await using var identity = IdentityDbContext.Create(fx.AppConnection);
        var actions = await identity.AuditEntries.AsNoTracking()
            .Where(row => row.TargetId == statementId.ToString() && row.Action.StartsWith("settlement.payout."))
            .OrderBy(row => row.OccurredAt).ToArrayAsync(ct);
        actions.Length.ShouldBe(2);
        actions.Select(row => row.Action).Order().ShouldBe(["settlement.payout.confirmed", "settlement.payout.requested"]);
        actions.Select(row => row.ActorId).Distinct().Count().ShouldBe(2);
    }
    [Theory]
    [InlineData("delivery")]
    [InlineData("pickup")]
    public async Task Accrued_cash_debt_disables_checkout_cash_for_both_fulfillments(string fulfillment)
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        await CompleteCashOrderAsync(data, ct, collectFullAmount: true);

        var expectedDebt = -(await manager.GetFromJsonAsync<JsonElement>($"/v1/r/settlements/{data.Restaurant.Id}", ct))
            .GetProperty("net").GetInt64();
        expectedDebt.ShouldBeGreaterThan(0);
        var otherCity = Ids.New();
        var cap = expectedDebt + 1;
        var (signedIn, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var identity = signedIn;
        var scope = new Scope(null);
        using var host = fx.CreatePaymentApi(overrides: new Dictionary<string, string?>
        {
            ["Finance:Debt:DefaultCap"] = cap.ToString(CultureInfo.InvariantCulture),
        }, configureServices: services => services.AddSingleton<IAdminCityScope>(scope));
        using var buyer = host.Client();
        buyer.DefaultRequestHeaders.Authorization = data.Customer.DefaultRequestHeaders.Authorization;
        var draft = JsonSerializer.SerializeToNode(data.Draft())!.AsObject();
        draft["fulfillment"] = fulfillment;

        using var before = await buyer.PostAsJsonAsync("/v1/checkout/quote", draft, ct);
        before.EnsureSuccessStatusCode();
        (await OrderingTestData.JsonAsync(before, ct)).GetProperty("payMethods").EnumerateArray()
            .Select(item => item.GetString()).ShouldContain("cash");

        await using (var db = FinanceDbContext.Create(fx.AppConnection))
        {
            db.Statements.Add(FrozenRestaurantStatement.Freeze(data.Restaurant.Id, otherCity, data.Restaurant.Name,
                Ids.New(), fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow(), "Synthetic carried debt", [], 1));
            await db.SaveChangesAsync(ct);
        }

        using var admin = host.Client();
        admin.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
        const string debtsPath = "/v1/admin/restaurant-debts";
        var global = await admin.GetFromJsonAsync<JsonElement>($"{debtsPath}?level=any&pageSize=100", ct);
        var accounts = global.GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("restaurantId").GetGuid() == data.Restaurant.Id).ToArray();
        accounts.Length.ShouldBe(2);
        accounts.Single(item => item.GetProperty("cityId").GetGuid() == data.Restaurant.CityId)
            .GetProperty("outstanding").GetInt64().ShouldBe(expectedDebt);
        accounts.Single(item => item.GetProperty("cityId").GetGuid() == otherCity)
            .GetProperty("outstanding").GetInt64().ShouldBe(1);
        foreach (var item in accounts)
        {
            item.GetProperty("cashDisabled").GetBoolean().ShouldBeFalse();
            item.GetProperty("restaurantOutstanding").GetInt64().ShouldBe(cap);
            item.GetProperty("checkoutCashDisabled").GetBoolean().ShouldBeTrue();
        }

        var globalFiltered = await admin.GetFromJsonAsync<JsonElement>($"{debtsPath}?cityId={data.Restaurant.CityId}&level=warn", ct);
        globalFiltered.GetProperty("items").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("restaurantOutstanding").GetInt64().ShouldBe(cap);

        scope.CityId = data.Restaurant.CityId;
        var scoped = await admin.GetFromJsonAsync<JsonElement>($"{debtsPath}?level=warn&pageSize=1", ct);
        scoped.GetProperty("total").GetInt32().ShouldBe(1);
        var account = scoped.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        account.GetProperty("outstanding").GetInt64().ShouldBe(expectedDebt);
        account.GetProperty("cashDisabled").GetBoolean().ShouldBeFalse();
        account.TryGetProperty("restaurantOutstanding", out _).ShouldBeFalse();
        account.TryGetProperty("checkoutCashDisabled", out _).ShouldBeFalse();
        using var forbidden = await admin.GetAsync($"{debtsPath}?cityId={otherCity}", ct);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var quote = await buyer.PostAsJsonAsync("/v1/checkout/quote", draft, ct);
        quote.EnsureSuccessStatusCode();
        var priced = await OrderingTestData.JsonAsync(quote, ct);
        priced.GetProperty("payMethods").EnumerateArray().Select(item => item.GetString()).ShouldNotContain("cash");

        using var rejected = await OrderingTestData.PlaceAsync(buyer, draft, ct);
        await OrderingTestData.ErrorAsync(rejected, HttpStatusCode.UnprocessableEntity, "CASH_NOT_ALLOWED", ct);
    }


    [Fact]
    public async Task Payment_and_statement_freeze_share_the_same_restaurant_lock()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        var delivered = await CompleteCashOrderAsync(data, ct, collectFullAmount: true);
        await MoveToClosedPeriodAsync(delivered, ct);

        var now = fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var payment = new RestaurantDebtPaid(Ids.New(), now, Ids.New(), data.Restaurant.Id, 10_000, "test");
        var (signedIn, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, ct, "payments.manage");
        using var identity = signedIn;
        using var host = fx.CreatePaymentApi(configureServices: services =>
        {
            services.AddSingleton<IAdminCityScope>(new Scope(data.Restaurant.CityId));
            services.AddSingleton<IAdminRiskConfirmation, AuthorizedTestConfirmation>();
        });
        using var admin = host.Client();
        admin.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
        admin.DefaultRequestHeaders.Add("Idempotency-Key", Ids.New().ToString());
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var consumer = scope.ServiceProvider.GetRequiredService<IIntegrationEventConsumer<RestaurantDebtPaid>>();
        var record = consumer.HandleAsync(payment, ct);
        var closing = admin.PostAsJsonAsync($"/v1/admin/settlements/restaurants/{data.Restaurant.Id}/finalize",
            new { cityId = data.Restaurant.CityId, reason = "Confirm the closed order set", password = "synthetic fixture value" }, ct);
        await Task.WhenAll(record, closing);
        using var frozen = await closing;
        frozen.EnsureSuccessStatusCode();
        var statement = await OrderingTestData.JsonAsync(frozen, ct);
        var included = statement.GetProperty("debtPayments").GetInt64();

        await using var db = FinanceDbContext.Create(fx.AppConnection);
        var rows = await db.DebtPayments.Where(row => row.PaymentId == payment.PaymentId).ToArrayAsync(ct);
        rows.ShouldHaveSingleItem();
        var pending = rows.Where(row => row.StatementId is null).Sum(row => row.Amount);
        (included + pending).ShouldBe(payment.AmountToman);
        var debt = await manager.GetFromJsonAsync<JsonElement>("/v1/r/debt", ct);
        debt.GetProperty("outstanding").GetInt64().ShouldBe(Math.Max(0, -statement.GetProperty("net").GetInt64() - pending));
    }

    private async Task<Guid> VerifyAccountAsync(PayoutBeneficiaryKind kind, Guid id, CancellationToken ct)
    {
        await using var db = OnboardingDbContext.Create(fx.AppConnection);
        var account = PayoutAccount.Verify(new PayoutBeneficiary(kind, id), Sheba.Create("IR580000000000000098765432").Value,
            "Checked Holder", Ids.New(), "Checked with the bank", fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow());
        db.PayoutAccounts.Add(account);
        await db.SaveChangesAsync(ct);
        return account.Id;
    }

    /// <summary>A restaurant statement only takes orders of closed periods, so the delivery moves to the last one.</summary>
    private async Task MoveToClosedPeriodAsync(Guid orderId, CancellationToken ct)
    {
        var delivered = SettlementPeriod.At(fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow()).From.AddHours(-1);
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        (await db.Orders.Where(order => order.Id == orderId)
            .ExecuteUpdateAsync(set => set.SetProperty(order => order.DeliveredAt, delivered), ct)).ShouldBe(1);
    }

    private static async Task<Guid> CompleteCashOrderAsync(CheckoutFixture data, CancellationToken ct, bool collectFullAmount = false)
    {
        await FulfillmentOrderTestData.UseOwnCourierAsync(data.Manager, ct);
        using var placed = await OrderingTestData.PlaceAsync(data.Customer, data.Draft(), ct);
        placed.EnsureSuccessStatusCode();
        var order = (await OrderingTestData.JsonAsync(placed, ct)).GetProperty("order");
        var id = order.GetProperty("id").GetGuid();
        var cashCollected = collectFullAmount ? order.GetProperty("totals").GetProperty("total").GetInt64() : 150_000;
        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "accept", new { prepMinutes = 20 }, ct);
        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "ready", new { courier = "own" }, ct);
        await FulfillmentOrderTestData.ActionAsync(data.Manager, id, "handover", new { }, ct);
        using var delivered = await FulfillmentOrderTestData.DeliverAsync(data.Manager, id, new { cashCollected }, ct);
        delivered.EnsureSuccessStatusCode();
        return id;
    }

    private sealed class Scope(Guid? cityId) : IAdminCityScope
    {
        public Guid? CityId { get; set; } = cityId;

        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(CityId));
    }

    private sealed class AuthorizedTestConfirmation : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(Result.Success());
    }
}
