using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Api.IntegrationTests.Payments;

public sealed class AdminPaymentActionTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const long Paid = 100_000;
    private readonly string _password = Ids.New().ToString("N");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_action_needs_a_signed_in_admin_with_the_payment_permission()
    {
        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, AdminPermissions.UsersView);
        using var unprivileged = admin;
        using var anonymous = fx.Api.Client();
        foreach (var route in new[] { Inquiry(Ids.New()), PaymentRefund(Ids.New()), OrderRefund(Ids.New()) })
        {
            using var unknown = await PostAsync(anonymous, route, Ids.New(), Form(1));
            unknown.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var denied = await PostAsync(unprivileged, route, Ids.New(), Form(1));
            denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [Fact]
    public async Task An_admin_of_another_city_cannot_act_on_a_payment_or_order()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (order, payment) = await new RefundTestData(fx).PaidOrderAsync(checkout, Ct);
        var orphan = await SeedAsync(succeeded: true);
        using var original = await AdminAsync();
        await using var app = App(Ids.New(), new Gateway());
        using var client = Client(app, original);

        foreach (var route in new[] { Inquiry(payment.Id), PaymentRefund(payment.Id), OrderRefund(order.Id), Inquiry(orphan.Id),
            PaymentRefund(orphan.Id) })
        {
            using var response = await PostAsync(client, route, Ids.New(), Form(1));
            await OrderingTestData.ErrorAsync(response, HttpStatusCode.Forbidden, "FORBIDDEN_CITY", Ct);
        }

        (await RefundsAsync(payment.Id)).ShouldBeEmpty();
        (await RefundsAsync(orphan.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Replaying_a_key_creates_one_refund_and_one_audit_entry_and_a_changed_body_is_a_mismatch()
    {
        var payment = await SeedAsync(succeeded: true);
        using var original = await AdminAsync();
        await using var app = App(null, new Gateway { SupportsPartialRefund = true });
        using var client = Client(app, original);
        var key = Ids.New();

        var responses = await Task.WhenAll(Enumerable.Range(0, 3)
            .Select(_ => PostAsync(client, PaymentRefund(payment.Id), key, Form(30_000))));

        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.Created);
                var body = await OrderingTestData.JsonAsync(response, Ct);
                body.GetProperty("method").GetString().ShouldBe("CARD");
                body.GetProperty("amount").GetInt64().ShouldBe(30_000);
                body.GetProperty("payer").GetString().ShouldBe("LOGHMECHI");
            }
        }

        using var mismatch = await PostAsync(client, PaymentRefund(payment.Id), key, Form(30_001));
        await OrderingTestData.ErrorAsync(mismatch, HttpStatusCode.Conflict, "IDEMPOTENCY_KEY_REUSED", Ct);
        using var wrongPassword = await PostAsync(client, PaymentRefund(payment.Id), key, Form(30_000, password: "wrong"));
        await OrderingTestData.ErrorAsync(wrongPassword, HttpStatusCode.BadRequest, "CONFIRM_PASSWORD_INVALID", Ct);

        var refund = (await RefundsAsync(payment.Id)).ShouldHaveSingleItem();
        refund.AmountToman.ShouldBe(30_000);
        await RefundTestData.EventuallyAsync(async () => await AuditCountAsync(payment.Id) > 0, Ct, TimeSpan.FromSeconds(20));
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        var action = await db.AdminPaymentActions.AsNoTracking().SingleAsync(value => value.PaymentId == payment.Id, Ct);
        action.RemainderBefore.ShouldBe(Paid);
        action.ResponseJson.ShouldNotContain(_password);

        // Delivering the event again must not add a second entry.
        await using var scope = app.Services.CreateAsyncScope();
        var audit = scope.ServiceProvider.GetServices<IIntegrationEventConsumer<AdminPaymentActionRecorded>>()
            .ShouldHaveSingleItem();
        var redelivered = new AdminPaymentActionRecorded(Ids.New(), action.At, action.ActorUserId, "payments.refund.requested", Ids.New());
        await audit.HandleAsync(redelivered, Ct);
        await audit.HandleAsync(redelivered, Ct);
        (await AuditCountAsync(redelivered.PaymentId)).ShouldBe(1);
        (await AuditCountAsync(payment.Id)).ShouldBe(1);

        var detail = await client.GetFromJsonAsync<JsonElement>($"/v1/admin/payments/{payment.Id}", Ct);
        detail.GetProperty("refundableAmount").GetInt64().ShouldBe(70_000);
        detail.GetProperty("canPartialRefund").GetBoolean().ShouldBeTrue();
        detail.GetProperty("actions").EnumerateArray().Select(value => value.GetString()).ShouldContain("REFUND");
        detail.GetProperty("refunds")[0].GetProperty("payer").GetString().ShouldBe("LOGHMECHI");
    }

    [Fact]
    public async Task Concurrent_refunds_never_exceed_the_paid_amount()
    {
        var payment = await SeedAsync(succeeded: true);
        using var original = await AdminAsync();
        await using var app = App(null, new Gateway { SupportsPartialRefund = true });
        using var client = Client(app, original);

        // Hold the payment row until every request waits for it, so they really compete for the remainder.
        await using var blocker = PaymentsDbContext.Create(fx.AppConnection);
        await using var transaction = await blocker.Database.BeginTransactionAsync(Ct);
        await blocker.Database.ExecuteSqlAsync($"SELECT 1 FROM payments.payments WHERE id = {payment.Id} FOR UPDATE", Ct);
        var pending = Enumerable.Range(0, 6)
            .Select(_ => PostAsync(client, PaymentRefund(payment.Id), Ids.New(), Form(40_000))).ToArray();
        // The activity view is frozen inside a transaction, so watch it from another connection.
        await using var monitor = PaymentsDbContext.Create(fx.AppConnection);
        await RefundTestData.EventuallyAsync(async () => await monitor.Database.SqlQuery<int>(
            $"SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE '%payments%'")
            .SingleAsync(Ct) >= pending.Length, Ct, TimeSpan.FromSeconds(30));
        await transaction.RollbackAsync(Ct);
        var responses = await Task.WhenAll(pending);

        responses.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(2);
        foreach (var response in responses)
        {
            using (response)
            {
                if (response.StatusCode != HttpStatusCode.Created)
                    await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "REFUND_EXCEEDS", Ct);
            }
        }

        (await RefundsAsync(payment.Id)).Sum(refund => refund.AmountToman).ShouldBe(80_000);
    }

    [Fact]
    public async Task Order_refund_returns_the_new_commission_and_respects_the_remainder_and_capability()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (order, payment) = await new RefundTestData(fx).PaidOrderAsync(checkout, Ct);
        using var original = await AdminAsync();
        await using var app = App(checkout.City.CityId, new Gateway { SupportsPartialRefund = true });
        using var client = Client(app, original);

        using var byPayment = await PostAsync(client, PaymentRefund(payment.Id), Ids.New(), Form(order.Total));
        await OrderingTestData.ErrorAsync(byPayment, HttpStatusCode.Conflict, "NOT_REFUNDABLE", Ct);
        using var above = await PostAsync(client, OrderRefund(order.Id), Ids.New(), Form(order.Total + 1, "RESTAURANT"));
        await OrderingTestData.ErrorAsync(above, HttpStatusCode.Conflict, "REFUND_EXCEEDS", Ct);

        await using var fullOnlyApp = App(checkout.City.CityId, new Gateway());
        using var fullOnly = Client(fullOnlyApp, original);
        using var partial = await PostAsync(fullOnly, OrderRefund(order.Id), Ids.New(), Form(50_000, "RESTAURANT"));
        await OrderingTestData.ErrorAsync(partial, HttpStatusCode.Conflict, "GATEWAY_NO_PARTIAL", Ct);

        using var accepted = await PostAsync(client, OrderRefund(order.Id), Ids.New(), Form(50_000, "RESTAURANT"));
        accepted.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await OrderingTestData.JsonAsync(accepted, Ct);
        body.GetProperty("payer").GetString().ShouldBe("RESTAURANT");
        body.GetProperty("newCommission").GetInt64().ShouldBe(
            Refund.CommissionAfter(order.ItemsTotal + order.DeliveryFee, 50_000, order.CommissionPercent));
        (await RefundsAsync(payment.Id)).ShouldHaveSingleItem().AmountToman.ShouldBe(50_000);
    }

    [Fact]
    public async Task Full_order_refund_is_conflict_for_active_card_and_cash_orders()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (online, payment) = await new RefundTestData(fx).PaidOrderAsync(checkout, Ct);
        var cash = await PersistedOrderTestData.SeedAsync(fx, checkout, OrderStatus.Placed, TimeProvider.System.GetUtcNow(), Ct,
            publishEvents: false);
        using var original = await AdminAsync();
        await using var app = App(checkout.City.CityId, new Gateway());
        using var client = Client(app, original);
        foreach (var order in new[] { online, cash })
        {
            using var response = await PostAsync(client, OrderRefund(order.Id), Ids.New(), Form(order.Total));
            await OrderingTestData.ErrorAsync(response, HttpStatusCode.Conflict, "ORDER_NOT_CANCELED", Ct);
        }

        (await RefundsAsync(payment.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Duplicate_payment_refunds_only_its_own_attempt_and_not_the_order_payment()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var (order, applied) = await new RefundTestData(fx).PaidOrderAsync(checkout, Ct);
        var now = TimeProvider.System.GetUtcNow();
        var duplicate = Payment.Initiate(order.Id, order.CustomerUserId, order.Total, "zibal", now.AddMinutes(15), now);
        duplicate.Attach(Ids.New().ToString("N"));
        duplicate.Succeed(new GatewayVerification(true, order.Total * 10, "FIXTURE-DUPLICATE", null), now).IsSuccess.ShouldBeTrue();
        duplicate.ClearDomainEvents();
        await using (var db = PaymentsDbContext.Create(fx.AppConnection))
        {
            db.Payments.Add(duplicate);
            await db.SaveChangesAsync(Ct);
        }

        using var original = await AdminAsync();
        await using var app = App(checkout.City.CityId, new Gateway());
        using var client = Client(app, original);
        var row = await client.GetFromJsonAsync<JsonElement>($"/v1/admin/payments/{duplicate.Id}", Ct);
        row.GetProperty("mismatch").GetProperty("type").GetString().ShouldBe("DUPLICATE");
        row.GetProperty("actions").EnumerateArray().Select(action => action.GetString()).ShouldContain("REFUND");

        using var response = await PostAsync(client, PaymentRefund(duplicate.Id), Ids.New(), Form(order.Total));
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await RefundsAsync(duplicate.Id)).ShouldHaveSingleItem().Status.ShouldBe(RefundStatus.ManualRequired);
        (await RefundsAsync(applied.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Cash_order_refund_is_refused_until_personal_codes_exist()
    {
        var checkout = await new OrderingTestData(fx).CheckoutAsync(Ct);
        using var customer = checkout.Customer;
        using var manager = checkout.Manager;
        var order = await PersistedOrderTestData.SeedAsync(fx, checkout, OrderStatus.Delivered, TimeProvider.System.GetUtcNow(), Ct,
            publishEvents: false);
        using var original = await AdminAsync();
        await using var app = App(checkout.City.CityId, new Gateway());
        using var client = Client(app, original);

        using var refund = await PostAsync(client, OrderRefund(order.Id), Ids.New(), Form(10_000));
        await OrderingTestData.ErrorAsync(refund, HttpStatusCode.Conflict, "NOT_REFUNDABLE", Ct);
        using var inquiry = await PostAsync(client, Inquiry(order.Id), Ids.New(), null);
        await OrderingTestData.ErrorAsync(inquiry, HttpStatusCode.Conflict, "NOT_INQUIRABLE", Ct);
        using var missing = await PostAsync(client, OrderRefund(Ids.New()), Ids.New(), Form(10_000));
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Invalid_input_is_a_bad_request()
    {
        var payment = await SeedAsync(succeeded: true);
        using var original = await AdminAsync();
        await using var app = App(null, new Gateway());
        using var client = Client(app, original);
        object[] forms =
        [
            Form(0), Form(Paid, "CUSTOMER"), Form(Paid, "RESTAURANT"), Form(Paid, reasonCode: "unknown"),
            Form(Paid, reason: "  short    "), Form(Paid, password: ""), Form(Paid, ticketId: new string('a', 65)),
        ];
        foreach (var form in forms)
        {
            using var response = await PostAsync(client, PaymentRefund(payment.Id), Ids.New(), form);
            await OrderingTestData.ErrorAsync(response, HttpStatusCode.BadRequest, "VALIDATION_FAILED", Ct);
        }

        using var withoutKey = await client.PostAsJsonAsync(PaymentRefund(payment.Id), Form(Paid), Ct);
        withoutKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await RefundsAsync(payment.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Wrong_passwords_are_refused_and_then_lock_the_admin()
    {
        var payment = await SeedAsync(succeeded: true);
        var (admin, adminId) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, "payments.manage");
        using var original = admin;
        await using var app = App(null, new Gateway(), realAdminId: adminId);
        using var client = Client(app, original);

        using var first = await PostAsync(client, PaymentRefund(payment.Id), Ids.New(), Form(Paid, password: "not-the-password"));
        await OrderingTestData.ErrorAsync(first, HttpStatusCode.BadRequest, "CONFIRM_PASSWORD_INVALID", Ct);
        var status = HttpStatusCode.BadRequest;
        for (var attempt = 0; attempt < 10 && status == HttpStatusCode.BadRequest; attempt++)
        {
            using var next = await PostAsync(client, PaymentRefund(payment.Id), Ids.New(), Form(Paid, password: "not-the-password"));
            status = next.StatusCode;
        }

        status.ShouldBe(HttpStatusCode.Locked);
        (await RefundsAsync(payment.Id)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_provider_failure_after_the_request_leaves_a_refund_an_admin_can_complete()
    {
        var payment = await SeedAsync(succeeded: true);
        using var original = await AdminAsync();
        await using var app = App(null, new Gateway());
        using var client = Client(app, original);
        using var requested = await PostAsync(client, PaymentRefund(payment.Id), Ids.New(), Form(Paid));
        requested.StatusCode.ShouldBe(HttpStatusCode.Created);

        using (var processor = ActivatorUtilities.CreateInstance<RefundProcessor>(app.Services))
        {
            await processor.RunOnceAsync(Ct);
        }

        var refund = (await RefundsAsync(payment.Id)).ShouldHaveSingleItem();
        refund.Status.ShouldBe(RefundStatus.ManualRequired);
        using var again = await PostAsync(client, PaymentRefund(payment.Id), Ids.New(), Form(1));
        await OrderingTestData.ErrorAsync(again, HttpStatusCode.Conflict, "REFUND_EXCEEDS", Ct);
        using var completed = await client.PostAsJsonAsync($"/v1/admin/payments/refunds/{refund.Id}/complete",
            new { bankReference = "BANK1234" }, Ct);
        completed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RefundsAsync(payment.Id)).ShouldHaveSingleItem().Status.ShouldBe(RefundStatus.Succeeded);
    }

    [Fact]
    public async Task Inquiry_is_safe_to_repeat_and_settles_once()
    {
        var payment = await SeedAsync(succeeded: false);
        using var original = await AdminAsync();
        var gateway = new Gateway { State = GatewayPaymentState.Pending };
        await using var app = App(null, gateway);
        using var client = Client(app, original);

        using var pending = await PostAsync(client, Inquiry(payment.Id), Ids.New(), null);
        pending.StatusCode.ShouldBe(HttpStatusCode.OK);
        var unanswered = await OrderingTestData.JsonAsync(pending, Ct);
        unanswered.GetProperty("answered").GetBoolean().ShouldBeFalse();
        unanswered.GetProperty("payment").GetProperty("state").GetString().ShouldBe("PENDING");

        gateway.State = GatewayPaymentState.PaidUnverified;
        var key = Ids.New();
        var responses = await Task.WhenAll(PostAsync(client, Inquiry(payment.Id), key, null),
            PostAsync(client, Inquiry(payment.Id), key, null), PostAsync(client, Inquiry(payment.Id), Ids.New(), null));
        foreach (var response in responses)
        {
            using (response)
            {
                response.StatusCode.ShouldBe(HttpStatusCode.OK);
                var body = await OrderingTestData.JsonAsync(response, Ct);
                body.GetProperty("answered").GetBoolean().ShouldBeTrue();
                body.GetProperty("payment").GetProperty("state").GetString().ShouldBe("SUCCESS");
            }
        }

        gateway.VerifyCalls.ShouldBe(1);
        var inquiries = gateway.InquiryCalls;
        using var replay = await PostAsync(client, Inquiry(payment.Id), key, null);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        gateway.InquiryCalls.ShouldBe(inquiries);
        using var otherTarget = await PostAsync(client, Inquiry((await SeedAsync(succeeded: false)).Id), key, null);
        await OrderingTestData.ErrorAsync(otherTarget, HttpStatusCode.Conflict, "IDEMPOTENCY_KEY_REUSED", Ct);

        // A later contradicting answer is reported, but it never changes the settled payment.
        gateway.State = GatewayPaymentState.Reversed;
        using var contradicted = await PostAsync(client, Inquiry(payment.Id), Ids.New(), null);
        contradicted.StatusCode.ShouldBe(HttpStatusCode.OK);
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        (await db.Payments.AsNoTracking().SingleAsync(value => value.Id == payment.Id, Ct)).Status.ShouldBe(PaymentStatus.Succeeded);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_old_payment_keeps_its_provider_after_its_gateway_is_off_or_archived(bool archived)
    {
        var now = TimeProvider.System.GetUtcNow();
        var retired = PaymentGatewaySetting.Add("zibal", 1, now).Value;
        retired.Enable(true, now).IsSuccess.ShouldBeTrue();
        if (archived)
            retired.Archive(now);
        else
            retired.Disable(now);
        var current = PaymentGatewaySetting.Add("zarinpal", 2, now).Value;
        current.Enable(true, now).IsSuccess.ShouldBeTrue();
        current.SetDefault(true);
        await using (var db = PaymentsDbContext.Create(fx.AppConnection))
        {
            await db.GatewaySettings.ExecuteDeleteAsync(Ct);
            db.GatewaySettings.AddRange(retired, current);
            await db.SaveChangesAsync(Ct);
        }

        var open = await SeedAsync(succeeded: false);
        using var original = await AdminAsync();
        var zibal = new Gateway { State = GatewayPaymentState.PaidUnverified, SupportsPartialRefund = true, RefundSucceeds = true };
        var zarinpal = new Gateway { Kind = "zarinpal", State = GatewayPaymentState.Failed };
        await using var app = App(null, zibal, other: zarinpal);
        using var client = Client(app, original);

        using var inquired = await PostAsync(client, Inquiry(open.Id), Ids.New(), null);
        inquired.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(inquired, Ct)).GetProperty("payment").GetProperty("state").GetString().ShouldBe("SUCCESS");
        zibal.InquiryCalls.ShouldBe(1);
        zarinpal.InquiryCalls.ShouldBe(0);

        using var refunded = await PostAsync(client, PaymentRefund(open.Id), Ids.New(), Form(30_000));
        refunded.StatusCode.ShouldBe(HttpStatusCode.Created);
        using (var processor = ActivatorUtilities.CreateInstance<RefundProcessor>(app.Services))
        {
            await processor.RunOnceAsync(Ct);
        }

        // The shared host sweeps the same table with the real plugins, so either sweep may have taken it.
        var refund = (await RefundsAsync(open.Id)).ShouldHaveSingleItem();
        refund.Status.ShouldBeOneOf(RefundStatus.Succeeded, RefundStatus.ManualRequired);
        // A sweep also takes pending refunds that other tests left behind, so look for this payment only.
        var calls = zibal.RefundedRefs.Count(reference => reference == open.ProviderRef);
        calls.ShouldBeLessThanOrEqualTo(1);
        refund.Status.ShouldBe(calls == 1 ? RefundStatus.Succeeded : RefundStatus.ManualRequired);
        zarinpal.RefundCalls.ShouldBe(0);
    }

    private static string Inquiry(Guid id) => $"/v1/admin/payments/{id}/inquiry";
    private static string PaymentRefund(Guid id) => $"/v1/admin/payments/{id}/refunds";
    private static string OrderRefund(Guid id) => $"/v1/admin/orders/{id}/refunds";

    private object Form(long amount, string payer = "LOGHMECHI", string reasonCode = "quality",
        string reason = "Checked with the customer", string? password = null, string? ticketId = null)
        => new { amount, payer, reasonCode, reason, password = password ?? _password, ticketId };

    private async Task<HttpClient> AdminAsync()
        => (await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, "payments.manage")).Client;

    private async Task<Payment> SeedAsync(bool succeeded)
    {
        var now = TimeProvider.System.GetUtcNow();
        var payment = Payment.Initiate(Ids.New(), Ids.New(), Paid, "zibal", now.AddMinutes(15), now);
        payment.Attach(Ids.New().ToString("N"));
        if (succeeded)
            payment.Succeed(new GatewayVerification(true, Paid * 10, "BANK0001", null), now).IsSuccess.ShouldBeTrue();
        payment.ClearDomainEvents();
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        db.Payments.Add(payment);
        await db.SaveChangesAsync(Ct);
        return payment;
    }

    private async Task<List<Refund>> RefundsAsync(Guid paymentId)
    {
        await using var db = PaymentsDbContext.Create(fx.AppConnection);
        return await db.Refunds.AsNoTracking().Where(refund => refund.PaymentId == paymentId).ToListAsync(Ct);
    }

    private async Task<int> AuditCountAsync(Guid subject)
    {
        await using var db = IdentityDbContext.Create(fx.AppConnection);
        return await db.AuditEntries.CountAsync(entry => entry.TargetId == subject.ToString(), Ct);
    }

    private WebApplicationFactory<Program> App(Guid? cityId, Gateway gateway, Guid? realAdminId = null, Gateway? other = null)
        => fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHostedService>();
            services.RemoveAll<IPaymentGateway>();
            services.AddSingleton<IPaymentGateway>(gateway);
            if (other is not null)
                services.AddSingleton<IPaymentGateway>(other);
            if (realAdminId is { } adminId)
            {
                services.PostConfigure<AdminPanelOptions>(options => options.Assignments[adminId.ToString("D")] =
                    new AdminPanelAssignment { Role = "super", Name = "Payments admin", Email = $"{adminId:N}@example.test" });
                return;
            }

            services.AddSingleton<IAdminCityScope>(new Assignment(cityId));
            services.AddSingleton<IAdminRiskConfirmation>(new Confirmation(_password));
        }));

    private static HttpClient Client(WebApplicationFactory<Program> app, HttpClient original)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        return client;
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string route, Guid key, object? body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, route);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, Ct);
    }

    private sealed class Assignment(Guid? cityId) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(cityId));
    }

    private sealed class Confirmation(string expected) : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(password == expected ? Result.Success() : Result.Failure(AdminActionErrors.InvalidPassword));
    }

    private sealed class Gateway : IPaymentGateway
    {
        private int _inquiries;
        private int _verifications;
        private int _refunds;

        public string Kind { get; init; } = "zibal";
        public bool IsConfigured => true;
        public bool SupportsRefund => true;
        public bool SupportsPartialRefund { get; init; }
        public bool RefundSucceeds { get; init; }
        public GatewayPaymentState State { get; set; }
        public int InquiryCalls => _inquiries;
        public int VerifyCalls => _verifications;
        public int RefundCalls => _refunds;
        public ConcurrentQueue<string> RefundedRefs { get; } = new();

        public Task<Result<GatewayInquiry>> InquireAsync(string providerRef, long amountRial, CancellationToken ct)
        {
            Interlocked.Increment(ref _inquiries);
            return Task.FromResult(Result<GatewayInquiry>.Success(new GatewayInquiry(State, amountRial)));
        }

        public Task<Result<GatewayVerification>> VerifyAsync(GatewayVerifyRequest request, CancellationToken ct)
        {
            Interlocked.Increment(ref _verifications);
            return Task.FromResult(Result<GatewayVerification>.Success(new GatewayVerification(true, request.AmountRial, "BANK1234", null)));
        }

        public Task<Result<GatewayRefundResult>> RefundAsync(GatewayRefundRequest request, CancellationToken ct)
        {
            Interlocked.Increment(ref _refunds);
            RefundedRefs.Enqueue(request.ProviderRef);
            return Task.FromResult(RefundSucceeds
                ? Result<GatewayRefundResult>.Success(new GatewayRefundResult("REFUND0001"))
                : Result<GatewayRefundResult>.Failure(PaymentErrors.GatewayError));
        }

        public Task<Result<GatewayStart>> StartAsync(GatewayStartRequest request, CancellationToken ct) => throw new NotSupportedException();

        public GatewayCallback? ParseCallback(IReadOnlyDictionary<string, string> query) => throw new NotSupportedException();
    }
}
