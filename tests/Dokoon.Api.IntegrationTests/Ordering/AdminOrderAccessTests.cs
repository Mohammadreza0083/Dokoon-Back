using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class AdminOrderAccessTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string AdminOrigin = "https://admin.loghmechiapp.ir";
    private const string StreamPath = "/v1/admin/orders/live/stream";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Live_stream_matches_the_city_snapshot_and_closes_on_session_revocation()
    {
        var city = Ids.New();
        var foreign = Ids.New();
        var (actor, sessionId, token) = await CreateBrowserSessionAsync();
        Guid localOrderId;
        await using (var scope = fx.Api.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            var local = CreateOrder("90901005", city, "09125432110", now);
            db.Orders.AddRange(local, CreateOrder("90901006", foreign, "09125432110", now));
            await db.SaveChangesAsync(Ct);
            localOrderId = local.Id;
        }

        await using var api = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IAdminCityScope>(new AssignedCity(city))));
        var cookie = $"{SessionCookie.AdminName}={token}";
        using var browser = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        browser.DefaultRequestHeaders.Add("Cookie", cookie);
        using var snapshot = await browser.GetAsync($"/v1/admin/orders/live?cityId={foreign}", Ct);
        snapshot.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var snapshotBody = JsonDocument.Parse(await snapshot.Content.ReadAsStringAsync(Ct));
        var snapshotOrder = snapshotBody.RootElement.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        snapshotOrder.GetProperty("id").GetGuid().ShouldBe(localOrderId);

        using var export = await browser.GetAsync($"/v1/admin/exports/orders?cityId={foreign}&filters%5BfulfillmentType%5D=DELIVERY&q=09125432110", Ct);
        export.StatusCode.ShouldBe(HttpStatusCode.OK);
        var exportJson = await export.Content.ReadAsStringAsync(Ct);
        using var exported = JsonDocument.Parse(exportJson);
        exported.RootElement.GetProperty("rows").GetArrayLength().ShouldBe(1);
        exportJson.ShouldContain("90901005");
        exportJson.ShouldNotContain("90901006");
        exportJson.ShouldNotContain("09125432110");

        var client = api.Server.CreateWebSocketClient();
        client.ConfigureRequest = request =>
        {
            request.Headers.Origin = AdminOrigin;
            request.Headers.Cookie = cookie;
        };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        using var socket = await client.ConnectAsync(new Uri($"wss://localhost{StreamPath}?cityId={foreign}"), deadline.Token);
        var initial = await ReadFrameAsync(socket, deadline.Token);
        initial.GetProperty("type").GetString().ShouldBe("order");
        initial.GetProperty("order").GetProperty("id").GetGuid().ShouldBe(localOrderId);
        var idleDeadline = await GetIdleDeadlineAsync(sessionId);

        await using (var scope = fx.Api.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            var order = await db.Orders.SingleAsync(o => o.Id == localOrderId, Ct);
            order.CancelByAdmin(actor, "Confirmed cancellation", now).IsSuccess.ShouldBeTrue();
            await db.SaveChangesAsync(Ct);
        }

        var removed = await ReadFrameAsync(socket, deadline.Token);
        removed.GetProperty("type").GetString().ShouldBe("removed");
        removed.GetProperty("id").GetGuid().ShouldBe(localOrderId);
        (await GetIdleDeadlineAsync(sessionId)).ShouldBe(idleDeadline);

        await using (var scope = fx.Api.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            var session = await db.Sessions.SingleAsync(row => row.Id == sessionId, Ct);
            session.Revoke("test", now);
            await db.SaveChangesAsync(Ct);
        }

        var close = await socket.ReceiveAsync(new ArraySegment<byte>(new byte[128]), deadline.Token);
        close.MessageType.ShouldBe(WebSocketMessageType.Close);
        close.CloseStatus.ShouldBe(WebSocketCloseStatus.PolicyViolation);
    }

    [Fact]
    public async Task Live_stream_rejects_bearer_auth_and_cross_origin_cookie_requests()
    {
        var (_, _, token) = await CreateBrowserSessionAsync();
        using var browser = fx.Api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var bearer = new HttpRequestMessage(HttpMethod.Get, StreamPath);
        bearer.Headers.Authorization = new("Bearer", token);
        bearer.Headers.Add("Origin", AdminOrigin);
        using var rejectedBearer = await browser.SendAsync(bearer, Ct);
        rejectedBearer.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var crossOrigin = new HttpRequestMessage(HttpMethod.Get, StreamPath);
        crossOrigin.Headers.Add("Cookie", $"{SessionCookie.AdminName}={token}");
        crossOrigin.Headers.Add("Origin", "https://panel.loghmechiapp.ir");
        using var rejectedOrigin = await browser.SendAsync(crossOrigin, Ct);
        rejectedOrigin.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Order_limits_are_global_and_only_super_can_write_one_audited_revision()
    {
        var (super, _, superToken) = await CreateBrowserSessionAsync(AdminOrderPermissions.Manage);
        var (_, _, cityToken) = await CreateBrowserSessionAsync(AdminOrderPermissions.Manage);
        var password = Ids.New().ToString("N");
        await using var api = fx.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminCityScope>(new GlobalAndCity(super, Ids.New()));
            services.AddSingleton<IAdminRiskConfirmation>(new OrderLimitsConfirmation(password));
        }));
        using var superClient = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        using var cityClient = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        superClient.DefaultRequestHeaders.Authorization = new("Bearer", superToken);
        cityClient.DefaultRequestHeaders.Authorization = new("Bearer", cityToken);

        const string route = "/v1/admin/settings/order-limits";
        using var initial = await cityClient.GetAsync(route, Ct);
        initial.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var initialBody = JsonDocument.Parse(await initial.Content.ReadAsStringAsync(Ct));
        initialBody.RootElement.GetProperty("paymentUnknownMin").GetInt32().ShouldBe(5);

        using var forbidden = await PutOrderLimitsAsync(cityClient, Ids.New(), password);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var wrong = await PutOrderLimitsAsync(superClient, Ids.New(), Ids.New().ToString("N"));
        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var invalid = await PutOrderLimitsAsync(superClient, Ids.New(), password, paymentUnknownMin: 241);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var key = Ids.New();
        using var saved = await PutOrderLimitsAsync(superClient, key, password);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var replay = await PutOrderLimitsAsync(superClient, key, password);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var display = await cityClient.GetAsync(route, Ct);
        display.StatusCode.ShouldBe(HttpStatusCode.OK);
        var expected = await saved.Content.ReadAsStringAsync(Ct);
        (await replay.Content.ReadAsStringAsync(Ct)).ShouldBe(expected);
        (await display.Content.ReadAsStringAsync(Ct)).ShouldBe(expected);
        using var displayBody = JsonDocument.Parse(expected);
        displayBody.RootElement.GetProperty("paymentUnknownMin").GetInt32().ShouldBe(8);

        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var policy = scope.ServiceProvider.GetRequiredService<IOrderStuckPolicy>();
        (await policy.ReadAsync(Ct)).ShouldBe(new OrderStuckLimits(8, 4, 6, 12));
        var revisions = await db.Database.SqlQuery<string>($"""
            SELECT json_build_object('before', previous_policy_json, 'after', policy_json, 'reason', reason)::text AS "Value"
            FROM ordering.order_limit_revisions WHERE actor_user_id = {super}
            """).ToArrayAsync(Ct);
        using var revision = JsonDocument.Parse(revisions.ShouldHaveSingleItem());
        revision.RootElement.GetProperty("before").GetProperty("paymentUnknownMin").GetInt32().ShouldBe(5);
        revision.RootElement.GetProperty("after").GetProperty("paymentUnknownMin").GetInt32().ShouldBe(8);
        revision.RootElement.GetProperty("reason").GetString().ShouldBe("Update stuck thresholds");
    }

    [Fact]
    public async Task Admin_search_uses_order_city_and_exact_normalized_phone_and_returns_only_a_mask()
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var city = Ids.New();
        var matches = CreateOrder("90901001", city, "09125432110", now);
        var outside = CreateOrder("90901002", Ids.New(), matches.RecipientPhone, now);
        db.Orders.AddRange(matches, outside);
        await db.SaveChangesAsync(Ct);

        var store = scope.ServiceProvider.GetRequiredService<IAdminOrderStore>();
        var page = await store.ListAsync(city, new AdminOrderFilter(null, " \u06F0\u06F9\u06F1\u06F2 5432110 ",
            "NEW", "DELIVERY", null, null, null, null, 1, 20), Ct);

        page.Total.ShouldBe(1);
        var item = page.Items.ShouldHaveSingleItem();
        item.Id.ShouldBe(matches.Id);
        item.CustomerPhone.ShouldBe("0912***2110");
        (await store.GetAsync(outside.Id, city, tracked: true, Ct)).ShouldBeNull();

        var live = await store.LiveAsync(city, 20, Ct);
        live.ShouldHaveSingleItem().Id.ShouldBe(matches.Id);
    }

    [Fact]
    public async Task Order_report_resolution_is_city_scoped_and_cannot_be_overwritten()
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var city = Ids.New();
        var localOrder = CreateOrder("90901003", city, "09125432110", now);
        var otherOrder = CreateOrder("90901004", Ids.New(), "09125432110", now);
        var localReport = new OrderReportEntry
        {
            Id = Ids.New(),
            OrderId = localOrder.Id,
            UserId = localOrder.CustomerUserId,
            TypeId = "delivery",
            Text = "Delivery issue",
            At = now,
        };
        var otherReport = new OrderReportEntry
        {
            Id = Ids.New(),
            OrderId = otherOrder.Id,
            UserId = otherOrder.CustomerUserId,
            TypeId = "delivery",
            Text = "Outside city",
            At = now,
        };
        db.Orders.AddRange(localOrder, otherOrder);
        db.OrderReports.AddRange(localReport, otherReport);
        await db.SaveChangesAsync(Ct);

        var store = scope.ServiceProvider.GetRequiredService<IAdminOrderReportStore>();
        var assignedReports = await store.ListAsync(city, null, 20, Ct);
        assignedReports.ShouldHaveSingleItem().Id.ShouldBe(localReport.Id);
        var forbidden = await store.ResolveAsync(otherReport.Id, city, "Contacted the customer", now, Ct);
        forbidden.Error.Code.ShouldBe(CommonErrors.NotFound.Code);

        (await store.ResolveAsync(localReport.Id, city, "Contacted the customer", now, Ct)).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
        var duplicate = await store.ResolveAsync(localReport.Id, city, "Another resolution", now, Ct);
        duplicate.Error.Code.ShouldBe("ORDER_REPORT_RESOLVED");
        var resolved = await store.ListAsync(city, null, 20, Ct);
        resolved.ShouldHaveSingleItem().Resolved.ShouldBeTrue();
    }

    [Theory]
    [InlineData("/v1/admin/orders/live")]
    [InlineData("/v1/admin/order-reports")]
    public async Task Admin_orders_require_an_admin_session(string route)
    {
        using var anonymous = fx.Api.CreateClient();
        using var response = await anonymous.GetAsync(route, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static Order CreateOrder(string number, Guid city, string phone, DateTimeOffset now)
    {
        var location = GeoPoint.Create(35, 51).Value;
        return Order.Place(new OrderPlacement(number, Ids.New(), Ids.New(), "Test Kitchen", location, 12m,
            new OrderAddress(Ids.New(), "Home", "Example Street 1", null, null, location, city), "Recipient",
            phone, "self", [new OrderLine(Ids.New(), "Pizza", 1, 100_000, 100_000, [])], 100_000L,
            20_000L, 0L, 120_000L, 20, 30, null, now, now.AddMinutes(5)));
    }

    private async Task<(Guid UserId, Guid SessionId, string Token)> CreateBrowserSessionAsync(params string[] extraPermissions)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<IdentityDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var tokens = services.GetRequiredService<ITokenService>();
        var phone = PhoneNumber.Create(ApiStackFixture.NewPhone()).Value;
        var user = User.Register(phone, now);
        var admin = AdminUser.Create(phone, [AdminOrderPermissions.Read, .. extraPermissions], null, now).Value;
        var token = tokens.NewToken();
        var session = Session.Start(user.Id, Audience.Admin, tokens.Hash(token), tokens.Hash(tokens.NewToken()),
            SessionPolicy.AdminBrowserDeviceId, now);
        db.AddRange(user, admin, session);
        await db.SaveChangesAsync(Ct);
        return (user.Id, session.Id, token);
    }

    private static async Task<JsonElement> ReadFrameAsync(WebSocket socket, CancellationToken ct)
    {
        using var frame = new MemoryStream();
        var buffer = new byte[4096];
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), ct);
            result.MessageType.ShouldBe(WebSocketMessageType.Text);
            frame.Write(buffer, 0, result.Count);
        }
        while (!result.EndOfMessage);

        using var parsed = JsonDocument.Parse(frame.ToArray());
        return parsed.RootElement.Clone();
    }

    private async Task<DateTimeOffset> GetIdleDeadlineAsync(Guid sessionId)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        return await db.Sessions.Where(session => session.Id == sessionId).Select(session => session.RefreshExpiresAt).SingleAsync(Ct);
    }

    private sealed class AssignedCity(Guid cityId) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(cityId));
    }

    private static async Task<HttpResponseMessage> PutOrderLimitsAsync(HttpClient client, Guid key, string password,
        int paymentUnknownMin = 8)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, "/v1/admin/settings/order-limits")
        {
            Content = JsonContent.Create(new
            {
                paymentUnknownMin,
                restaurantMin = 4,
                courierMin = 6,
                customerMin = 12,
                reason = "  Update stuck thresholds  ",
                password
            }),
        };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, Ct);
    }

    private sealed class GlobalAndCity(Guid super, Guid city) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(actorUserId == super ? null : city));
    }

    private sealed class OrderLimitsConfirmation(string password) : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string supplied, CancellationToken ct)
            => Task.FromResult(password == supplied ? Result.Success() : Result.Failure(AdminActionErrors.InvalidPassword));
    }
}
