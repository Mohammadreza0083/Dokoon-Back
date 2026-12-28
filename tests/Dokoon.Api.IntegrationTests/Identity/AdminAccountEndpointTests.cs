using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Geo.Domain.Cities;
using Dokoon.Modules.Geo.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Application.Sessions;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Dokoon.Api.IntegrationTests.Identity;

public sealed class AdminAccountEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/admin/admins";
    private const string Reason = "Verified by the synthetic account owner";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Super_admin_creates_a_masked_city_account_that_is_invited_and_scoped_without_configuration()
    {
        var cityId = await CityAsync();
        using var root = await SignedInAsync("super");
        var phone = ApiStackFixture.NewPhone();
        var email = NewEmail();
        var body = new { name = "City operator", mobile = phone, email, role = "city", cityId, reason = Reason, password = root.Password };
        var key = Ids.New().ToString();

        using var created = await SendAsync(root, Path, body, key);

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var raw = await created.Content.ReadAsStringAsync(Ct);
        raw.ShouldNotContain(phone);
        raw.ShouldNotContain(root.Password);
        var account = JsonDocument.Parse(raw).RootElement;
        account.GetProperty("mobileMasked").GetString().ShouldBe(phone[..4] + "***" + phone[^4..]);
        account.GetProperty("role").GetString().ShouldBe("city");
        account.GetProperty("city").GetProperty("id").GetGuid().ShouldBe(cityId);
        account.GetProperty("active").GetBoolean().ShouldBeTrue();
        account.GetProperty("lastLoginAt").ValueKind.ShouldBe(JsonValueKind.Null);
        var id = account.GetProperty("id").GetGuid();

        using var replay = await SendAsync(root, Path, body, key);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await replay.Content.ReadAsStringAsync(Ct)).ShouldBe(raw);

        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var canonical = PhoneNumber.Create(phone).Value;
        (await db.OtpChallenges.CountAsync(row => row.Phone == canonical.Value, Ct)).ShouldBe(1);
        var admin = await db.AdminUsers.SingleAsync(row => row.Id == id, Ct);
        admin.NeedsPassword.ShouldBeTrue();
        admin.Permissions.ShouldNotContain(AdminPermissions.AdminsManage);
        admin.Permissions.ShouldContain(AdminPermissions.OrdersView);
        var audit = await db.AuditEntries.SingleAsync(row => row.TargetId == id.ToString() && row.Action == AuditActions.AdminCreated, Ct);
        audit.Details.ShouldNotBeNull();
        audit.Details.ShouldContain(Reason);
        audit.Details.ShouldNotContain(phone);
        audit.Details.ShouldNotContain(root.Password);

        var user = (await scope.ServiceProvider.GetRequiredService<SessionIssuer>().IssueAsync(canonical, Audience.Admin, null, Ct)).Value;
        await db.SaveChangesAsync(Ct);
        var userId = await db.Users.Where(row => row.Phone == canonical.Value).Select(row => row.Id).SingleAsync(Ct);
        user.AccessToken.ShouldNotBeNullOrEmpty();
        (await scope.ServiceProvider.GetRequiredService<IAdminCityScope>().GetAsync(userId, Ct)).ShouldBe(new AdminCityScope(cityId));

        using var list = await root.Client.GetAsync(Path, Ct);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        var listed = await list.Content.ReadAsStringAsync(Ct);
        listed.ShouldNotContain(phone);
        JsonDocument.Parse(listed).RootElement.GetProperty("items").EnumerateArray()
            .Count(item => item.GetProperty("id").GetGuid() == id).ShouldBe(1);
    }

    [Fact]
    public async Task Create_checks_the_password_the_duplicate_identity_and_the_role_city_pair()
    {
        var cityId = await CityAsync();
        using var root = await SignedInAsync("super");
        var phone = ApiStackFixture.NewPhone();
        var email = NewEmail();

        using (var wrong = await SendAsync(root, Path,
            new { name = "New operator", mobile = phone, email, role = "super", reason = Reason, password = "not-the-password" }))
        {
            await OrderingTestData.ErrorAsync(wrong, HttpStatusCode.BadRequest, "CONFIRM_PASSWORD_INVALID", Ct);
        }

        object[] invalid =
        [
            new { name = "New operator", mobile = phone, email, role = "city", reason = Reason, password = root.Password },
            new { name = "New operator", mobile = phone, email, role = "super", cityId, reason = Reason, password = root.Password },
            new { name = "New operator", mobile = phone, email, role = "city", cityId = Ids.New(), reason = Reason, password = root.Password },
            new { name = "New operator", mobile = phone, email, role = "owner", reason = Reason, password = root.Password },
            new { name = "New operator", mobile = phone, email = "not an email", role = "super", reason = Reason, password = root.Password },
            new { name = "New operator", mobile = "123", email, role = "super", reason = Reason, password = root.Password },
            new { name = "New operator", mobile = phone, email, role = "super", reason = "  short  ", password = root.Password },
        ];
        foreach (var body in invalid)
        {
            using var rejected = await SendAsync(root, Path, body);
            await OrderingTestData.ErrorAsync(rejected, HttpStatusCode.BadRequest, "VALIDATION_FAILED", Ct);
        }

        using var created = await SendAsync(root, Path,
            new { name = "New operator", mobile = phone, email, role = "super", reason = Reason, password = root.Password });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var samePhone = await SendAsync(root, Path,
            new { name = "New operator", mobile = phone, email = NewEmail(), role = "super", reason = Reason, password = root.Password });
        await OrderingTestData.ErrorAsync(samePhone, HttpStatusCode.Conflict, "ADMIN_EXISTS", Ct);
        using var sameEmail = await SendAsync(root, Path, new
        {
            name = "New operator",
            mobile = ApiStackFixture.NewPhone(),
            email = email.ToUpperInvariant(),
            role = "super",
            reason = Reason,
            password = root.Password
        });
        await OrderingTestData.ErrorAsync(sameEmail, HttpStatusCode.Conflict, "ADMIN_EXISTS", Ct);

        using var noKey = await root.Client.PostAsJsonAsync(Path, new { }, Ct);
        noKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Disabling_ends_every_session_at_once_and_is_audited_and_replayed_once()
    {
        using var root = await SignedInAsync("super");
        using var target = await SignedInAsync("super");
        (await target.Client.GetAsync(Path, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = new { active = false, reason = Reason, password = root.Password };
        var key = Ids.New().ToString();

        using var disabled = await SendAsync(root, $"{Path}/{target.AdminId}/status", body, key);
        disabled.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await disabled.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("active").GetBoolean().ShouldBeFalse();
        (await target.Client.GetAsync(Path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var replay = await SendAsync(root, $"{Path}/{target.AdminId}/status", body, key);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        await using var db = IdentityDbContext.Create(fx.AppConnection);
        (await db.AuditEntries.CountAsync(row => row.TargetId == target.AdminId.ToString() &&
            row.Action == AuditActions.AdminStatusChanged, Ct)).ShouldBe(1);

        using var enabled = await SendAsync(root, $"{Path}/{target.AdminId}/status",
            new { active = true, reason = string.Concat(Enumerable.Repeat("\u062F\u0644\u06CC\u0644", 125)), password = root.Password });
        enabled.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await target.Client.GetAsync(Path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Self_disable_unknown_accounts_and_bad_input_are_refused()
    {
        using var root = await SignedInAsync("super");

        using var self = await SendAsync(root, $"{Path}/{root.AdminId}/status", new { active = false, reason = Reason, password = root.Password });
        await OrderingTestData.ErrorAsync(self, HttpStatusCode.Conflict, "ADMIN_SELF_DISABLE", Ct);
        using var unknown = await SendAsync(root, $"{Path}/{Ids.New()}/status", new { active = false, reason = Reason, password = root.Password });
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var missing = await SendAsync(root, $"{Path}/{root.AdminId}/status", new { reason = Reason, password = root.Password });
        await OrderingTestData.ErrorAsync(missing, HttpStatusCode.BadRequest, "VALIDATION_FAILED", Ct);
    }

    [Fact]
    public async Task Two_supers_that_disable_each_other_at_once_leave_one_active()
    {
        await using var api = fx.CreatePaymentApi();
        using var first = await SignedInAsync("super", api: api);
        using var second = await SignedInAsync("super", api: api);

        var results = await Task.WhenAll(
            SendAsync(first, $"{Path}/{second.AdminId}/status", new { active = false, reason = Reason, password = first.Password }),
            SendAsync(second, $"{Path}/{first.AdminId}/status", new { active = false, reason = Reason, password = second.Password }));

        results.Count(response => response.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        foreach (var response in results) response.Dispose();
        await using var db = IdentityDbContext.Create(fx.AppConnection);
        (await db.AdminUsers.CountAsync(row => (row.Id == first.AdminId || row.Id == second.AdminId) && row.IsActive, Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task City_admins_customers_and_anonymous_callers_are_refused_before_any_replay()
    {
        var cityId = await CityAsync();
        using var city = await SignedInAsync("city", cityId);
        using var customer = await fx.SignedInAsync();
        using var anonymous = fx.Api.Client();

        (await city.Client.GetAsync(Path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var create = await SendAsync(city, Path, new { });
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var status = await SendAsync(city, $"{Path}/{city.AdminId}/status", new { active = true });
        status.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await customer.GetAsync(Path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await anonymous.GetAsync(Path, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await anonymous.PostAsJsonAsync(Path, new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static string NewEmail() => $"{Ids.New():N}@example.test";

    private static async Task<HttpResponseMessage> SendAsync(SignedIn admin, string path, object body, string? key = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key ?? Ids.New().ToString());
        return await admin.Client.SendAsync(request, Ct);
    }

    private async Task<Guid> CityAsync()
    {
        await using var db = GeoDbContext.Create(fx.AppConnection);
        var city = City.Create("Adm-" + Ids.New().ToString("N")[..6], GeoPoint.Create(35.7, 51.4).Value, 5);
        db.Cities.Add(city);
        await db.SaveChangesAsync(Ct);
        return city.Id;
    }

    private async Task<SignedIn> SignedInAsync(string role, Guid? cityId = null, StackApiFactory? api = null)
    {
        api ??= fx.Api;
        await using var scope = api.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var identity = services.GetRequiredService<IdentityDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var phone = PhoneNumber.Create(ApiStackFixture.NewPhone()).Value;
        var password = Ids.New().ToString("N");
        var admin = AdminUser.Create(phone, [AdminPermissions.AdminsManage], null, now).Value;
        admin.SetPasswordHash(services.GetRequiredService<IPasswordHasher>().Hash(password), now);
        identity.AdminUsers.Add(admin);
        services.GetRequiredService<IOptions<AdminPanelOptions>>().Value.Assignments[admin.Id.ToString()] =
            new AdminPanelAssignment { Role = role, CityId = cityId, Name = "Test operator", Email = $"{admin.Id:N}@example.test" };
        var session = await services.GetRequiredService<SessionIssuer>().IssueAsync(phone, Audience.Admin, null, Ct);
        await identity.SaveChangesAsync(Ct);
        var client = api.Client();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.Value.AccessToken);
        return new SignedIn(client, admin.Id, password);
    }

    private sealed record SignedIn(HttpClient Client, Guid AdminId, string Password) : IDisposable
    {
        public void Dispose() => Client.Dispose();
    }
}
