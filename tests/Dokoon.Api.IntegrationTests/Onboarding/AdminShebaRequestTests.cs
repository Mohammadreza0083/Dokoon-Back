using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Notifications;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Notifications.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Api.IntegrationTests.Onboarding;

public sealed partial class AdminShebaRequestTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/admin/sheba-requests";
    private const string NewAccount = "IR580000000000000098765432";
    private const string Reason = "Checked against the synthetic bank letter";
    private static readonly string NewMasked = Sheba.Create(NewAccount).Value.Masked;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Approval_makes_the_new_account_active_once_and_never_shows_a_full_account()
    {
        using var admin = await AdminAsync("super");
        var (partner, userId, requestId) = await RequestAsync(DocumentOwner.Restaurant);
        using var manager = partner;

        var row = (await PageAsync(admin, "PENDING")).Single(item => item.GetProperty("id").GetGuid() == requestId);
        row.GetProperty("kind").GetString().ShouldBe("RESTAURANT");
        row.GetProperty("name").GetString().ShouldBe("Test Kitchen");
        row.GetProperty("oldSheba").GetString().ShouldBe(OnboardingTestData.MaskedSheba);
        row.GetProperty("newSheba").GetString().ShouldBe(NewMasked);
        row.GetProperty("otpVerified").GetBoolean().ShouldBeTrue();
        row.GetProperty("holderMatches").GetBoolean().ShouldBeFalse();
        row.GetProperty("status").GetString().ShouldBe("PENDING");
        foreach (var name in new[] { "ownerName", "holderName", "bank", "submittedAt" })
        {
            row.GetProperty(name).ValueKind.ShouldBe(JsonValueKind.String);
        }

        var key = Ids.New().ToString();
        var body = new { decision = "APPROVE", reason = Reason, password = admin.Password };
        using var approved = await DecideAsync(admin, requestId, body, key);
        var raw = await approved.Content.ReadAsStringAsync(Ct);
        approved.StatusCode.ShouldBe(HttpStatusCode.OK, raw);
        raw.ShouldNotContain(NewAccount);
        raw.ShouldNotContain(OnboardingTestData.ValidSheba);
        var decided = JsonDocument.Parse(raw).RootElement;
        decided.GetProperty("status").GetString().ShouldBe("APPROVED");
        decided.GetProperty("oldSheba").GetString().ShouldBe(OnboardingTestData.MaskedSheba);

        using var replay = await DecideAsync(admin, requestId, body, key);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await replay.Content.ReadAsStringAsync(Ct)).ShouldBe(raw);
        using var again = await DecideAsync(admin, requestId, body);
        await ProblemAsync(again, HttpStatusCode.Conflict, "SHEBA_REQUEST_NOT_PENDING");

        using var profile = await manager.GetAsync("/v1/r/me", Ct);
        var me = await OnboardingTestData.JsonAsync(profile, HttpStatusCode.OK, Ct);
        me.GetProperty("shebaMasked").GetString().ShouldBe(NewMasked);
        me.GetProperty("pendingShebaChange").GetBoolean().ShouldBeFalse();
        (await PageAsync(admin, "PENDING")).ShouldNotContain(item => item.GetProperty("id").GetGuid() == requestId);
        (await PageAsync(admin, "APPROVED")).ShouldContain(item => item.GetProperty("id").GetGuid() == requestId);

        await using (var onboarding = OnboardingDbContext.Create(fx.AppConnection))
        {
            (await onboarding.RestaurantApplications.SingleAsync(item => item.ManagerUserId == userId, Ct)).Sheba.ShouldBe(NewAccount);
        }

        var audit = await AuditAsync(requestId);
        audit.Action.ShouldBe("sheba.change.approved");
        audit.ActorId.ShouldNotBeNull();
        audit.Details.ShouldNotBeNull();
        audit.Details.ShouldContain(Reason);
        audit.Details.ShouldNotContain(NewAccount);
        audit.Details.ShouldNotContain(OnboardingTestData.ValidSheba);
        audit.Details.ShouldNotContain(admin.Password);
        var log = string.Join("\n", fx.Api.Logs.Events.Select(entry => entry.RenderMessage() + " " + string.Join(' ', entry.Properties.Values)));
        log.ShouldNotContain(NewAccount);
        log.ShouldNotContain(admin.Password);
    }

    [Fact]
    public async Task Rejection_keeps_the_old_account_and_queues_the_reason_for_the_applicant()
    {
        using var admin = await AdminAsync("super");
        var (partner, userId, requestId) = await RequestAsync(DocumentOwner.Courier);
        using var courier = partner;
        var reason = "\u0646\u0627\u0645 " + new string('\u06A9', 496);

        using var rejected = await DecideAsync(admin, requestId, new { decision = "REJECT", reason, password = admin.Password });

        (await OnboardingTestData.JsonAsync(rejected, HttpStatusCode.OK, Ct)).GetProperty("status").GetString().ShouldBe("REJECTED");
        await using (var onboarding = OnboardingDbContext.Create(fx.AppConnection))
        {
            (await onboarding.Couriers.SingleAsync(item => item.UserId == userId, Ct)).Sheba.ShouldBe(OnboardingTestData.ValidSheba);
        }

        (await AuditAsync(requestId)).Action.ShouldBe("sheba.change.rejected");
        await using var notifications = NotificationsDbContext.Create(fx.AppConnection);
        var notice = await EventuallyAsync(() => notifications.Notifications.AsNoTracking()
            .SingleOrDefaultAsync(item => item.RecipientId == userId && item.Kind == "sheba_change_rejected", Ct));
        notice.Audience.ShouldBe("partner");
        notice.Body.ShouldBe(reason);

        (await courier.PostAsync("/v1/c/sheba-change/otp", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_rejection_sms_carries_only_the_reason_to_the_applicant()
    {
        var phone = ApiStackFixture.NewPhone();
        using var signedIn = await fx.SignedInAsync(phone: phone);
        var userId = await new CatalogTestData(fx).UserIdOfAsync(phone, Ct);
        var sms = new NotificationDispatchTests.RecordingSms();
        await using var host = NotificationDispatchTests.Host(fx, new NotificationDispatchTests.RecordingPush("fcm"), sms, configured: true);
        var notification = await NotificationDispatchTests.SeedAsync(fx, "partner", userId, "sheba_change_rejected");

        await NotificationDispatchTests.PublishAsync(host, notification);
        await NotificationDispatchTests.PublishAsync(host, notification);

        // The host also delivers rejections that other tests left in the shared outbox.
        var call = sms.Calls.Where(sent => sent.Phone == phone).ShouldHaveSingleItem();
        call.Template.ShouldBe("test-sheba-rejection");
        call.Values.ShouldBe(["Test body"]);
    }

    [Fact]
    public async Task Concurrent_opposite_decisions_leave_exactly_one_outcome()
    {
        using var first = await AdminAsync("super");
        using var second = await AdminAsync("super");
        var (partner, userId, requestId) = await RequestAsync(DocumentOwner.Restaurant);
        partner.Dispose();

        var results = await Task.WhenAll(
            DecideAsync(first, requestId, new { decision = "APPROVE", reason = Reason, password = first.Password }),
            DecideAsync(second, requestId, new { decision = "REJECT", reason = Reason, password = second.Password }));

        results.Select(response => response.StatusCode).ShouldBe([HttpStatusCode.OK, HttpStatusCode.Conflict], ignoreOrder: true);
        var approved = results[0].StatusCode == HttpStatusCode.OK;
        foreach (var response in results) response.Dispose();
        await using var db = OnboardingDbContext.Create(fx.AppConnection);
        (await db.RestaurantApplications.SingleAsync(item => item.ManagerUserId == userId, Ct)).Sheba
            .ShouldBe(approved ? NewAccount : OnboardingTestData.ValidSheba);
        (await AuditAsync(requestId)).Action.ShouldBe(approved ? "sheba.change.approved" : "sheba.change.rejected");
    }

    [Fact]
    public async Task Invalid_input_and_a_wrong_password_change_nothing()
    {
        using var admin = await AdminAsync("super");
        var (partner, _, requestId) = await RequestAsync(DocumentOwner.Courier);
        partner.Dispose();
        object[] invalid =
        [
            new { decision = "MAYBE", reason = Reason, password = admin.Password },
            new { decision = "APPROVE", reason = "   short   ", password = admin.Password },
            new { decision = "REJECT", reason = new string('a', 501), password = admin.Password },
            new { decision = "APPROVE", reason = Reason },
        ];
        foreach (var body in invalid)
        {
            using var refused = await DecideAsync(admin, requestId, body);
            await ProblemAsync(refused, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        }

        using var wrong = await DecideAsync(admin, requestId, new { decision = "APPROVE", reason = Reason, password = "not-the-password" });
        await ProblemAsync(wrong, HttpStatusCode.BadRequest, "CONFIRM_PASSWORD_INVALID");
        using var unknown = await DecideAsync(admin, Ids.New(), new { decision = "APPROVE", reason = Reason, password = admin.Password });
        await ProblemAsync(unknown, HttpStatusCode.Conflict, "SHEBA_REQUEST_NOT_PENDING");
        using var status = await admin.Client.GetAsync(Path + "?status=OTHER", Ct);
        await ProblemAsync(status, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        using var size = await admin.Client.GetAsync(Path + "?pageSize=101", Ct);
        await ProblemAsync(size, HttpStatusCode.BadRequest, "VALIDATION_FAILED");
        (await PageAsync(admin, "PENDING")).ShouldContain(item => item.GetProperty("id").GetGuid() == requestId);
    }

    [Fact]
    public async Task Only_a_super_admin_may_read_decide_or_replay()
    {
        using var super = await AdminAsync("super");
        using var city = await AdminAsync("city", Ids.New());
        using var customer = await fx.SignedInAsync();
        using var anonymous = fx.Api.Client();
        var (partner, _, requestId) = await RequestAsync(DocumentOwner.Courier);
        partner.Dispose();
        var key = Ids.New().ToString();
        var body = new { decision = "APPROVE", reason = Reason, password = super.Password };
        using var approved = await DecideAsync(super, requestId, body, key);
        approved.StatusCode.ShouldBe(HttpStatusCode.OK);

        foreach (var (client, expected) in new[] { (city.Client, HttpStatusCode.Forbidden), (customer, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
        {
            using var read = await client.GetAsync(Path, Ct);
            read.StatusCode.ShouldBe(expected);
            using var decide = await SendAsync(client, requestId, body, key);
            decide.StatusCode.ShouldBe(expected);
        }

        // The same admin, reduced to one city, no longer gets the stored answer.
        Assignments()[super.AdminId.ToString()] = Assignment("city", Ids.New(), super.AdminId);
        using var replay = await DecideAsync(super, requestId, body, key);
        await ProblemAsync(replay, HttpStatusCode.Forbidden, "FORBIDDEN_ROLE");
    }

    private async Task<(HttpClient Client, Guid UserId, Guid RequestId)> RequestAsync(DocumentOwner kind)
    {
        var phone = ApiStackFixture.NewPhone();
        var catalog = new CatalogTestData(fx);
        var now = TimeProvider.System.GetUtcNow();
        await using var context = OnboardingDbContext.Create(fx.AppConnection);
        HttpClient client;
        Guid userId;
        if (kind == DocumentOwner.Courier)
        {
            (client, _) = await new OnboardingTestData(fx).CourierSignInAsync(phone, Ct);
            userId = await catalog.UserIdOfAsync(phone, Ct);
            var courier = Courier.RegisterIndependent(userId, new IndependentCourierRegistration("Test Courier",
                NationalId.Create("1234567891").Value, "12\u062834567", VehicleType.Car, Sheba.Create(OnboardingTestData.ValidSheba).Value), now).Value;
            courier.Approve(now).IsSuccess.ShouldBeTrue();
            context.Couriers.Add(courier);
        }
        else
        {
            var city = await catalog.CityAsync(Ct);
            client = await fx.SignedInAsync("restaurant", phone);
            userId = await catalog.UserIdOfAsync(phone, Ct);
            await catalog.RestaurantAsync(city, Ct, manager: userId, active: true);
            var application = RestaurantApplication.Submit(userId, new RestaurantRegistration("Test Kitchen", "12 Test Street",
                city.Center.Lat, city.Center.Lng, city.CityId, Sheba.Create(OnboardingTestData.ValidSheba).Value, true), now).Value;
            application.Approve(now).IsSuccess.ShouldBeTrue();
            context.RestaurantApplications.Add(application);
        }

        var request = ShebaChangeRequest.Request(userId, kind, OnboardingTestData.ValidSheba, NewAccount, false, now).Value;
        context.ShebaChangeRequests.Add(request);
        await context.SaveChangesAsync(Ct);
        return (client, userId, request.Id);
    }

    private static Task<HttpResponseMessage> DecideAsync(SignedInAdmin admin, Guid id, object body, string? key = null)
        => SendAsync(admin.Client, id, body, key);

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, Guid id, object body, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Path}/{id}/decision") { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Ids.New().ToString());
        return await client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement[]> PageAsync(SignedInAdmin admin, string status)
    {
        using var response = await admin.Client.GetAsync($"{Path}?status={status}&page=1&pageSize=100", Ct);
        var raw = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, raw);
        raw.ShouldNotContain(NewAccount);
        raw.ShouldNotContain(OnboardingTestData.ValidSheba);
        var page = JsonDocument.Parse(raw).RootElement;
        page.GetProperty("page").GetInt32().ShouldBe(1);
        page.GetProperty("pageSize").GetInt32().ShouldBe(100);
        var items = page.GetProperty("items").EnumerateArray().ToArray();
        page.GetProperty("total").GetInt32().ShouldBe(items.Length);
        return items;
    }

    private async Task<AuditEntry> AuditAsync(Guid requestId)
    {
        await using var db = IdentityDbContext.Create(fx.AppConnection);
        var target = requestId.ToString();
        return await EventuallyAsync(() => db.AuditEntries.AsNoTracking().SingleOrDefaultAsync(row => row.TargetId == target, Ct));
    }

    private static async Task<T> EventuallyAsync<T>(Func<Task<T?>> read) where T : class
    {
        for (var attempt = 0; attempt < 120; attempt++)
        {
            if (await read() is { } value)
            {
                return value;
            }

            await Task.Delay(250, Ct);
        }

        throw new TimeoutException("The outbox did not deliver the event in time.");
    }

    private static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode expected, string code)
    {
        var raw = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(expected, raw);
        JsonDocument.Parse(raw).RootElement.GetProperty("code").GetString().ShouldBe(code);
    }

    private IDictionary<string, AdminPanelAssignment> Assignments()
        => fx.Api.Services.GetRequiredService<IOptions<AdminPanelOptions>>().Value.Assignments;

    private static AdminPanelAssignment Assignment(string role, Guid? cityId, Guid adminId)
        => new() { Role = role, CityId = cityId, Name = "Test reviewer", Email = $"{adminId:N}@example.test" };

    private async Task<SignedInAdmin> AdminAsync(string role, Guid? cityId = null)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var identity = services.GetRequiredService<IdentityDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var phone = PhoneNumber.Create(ApiStackFixture.NewPhone()).Value;
        var password = Ids.New().ToString("N");
        var admin = AdminUser.Create(phone, ["partners.review"], null, now).Value;
        admin.SetPasswordHash(services.GetRequiredService<IPasswordHasher>().Hash(password), now);
        identity.AdminUsers.Add(admin);
        Assignments()[admin.Id.ToString()] = Assignment(role, cityId, admin.Id);
        var session = await services.GetRequiredService<SessionIssuer>().IssueAsync(phone, Audience.Admin, null, Ct);
        await identity.SaveChangesAsync(Ct);
        var client = fx.Api.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Value.AccessToken);
        return new SignedInAdmin(client, admin.Id, password);
    }

    private sealed record SignedInAdmin(HttpClient Client, Guid AdminId, string Password) : IDisposable
    {
        public void Dispose() => Client.Dispose();
    }
}
