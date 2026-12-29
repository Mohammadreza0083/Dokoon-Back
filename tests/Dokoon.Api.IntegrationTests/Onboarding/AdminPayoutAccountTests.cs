using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.BuildingBlocks.Infrastructure.Idempotency;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Finance.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Onboarding;

/// <summary>Manual checks of the account holder. Shares the sign-in helpers of the Sheba request tests.</summary>
public sealed partial class AdminShebaRequestTests
{
    private const string Holder = "Checked Holder";
    private const string Accounts = "/v1/admin/payout-accounts";

    [Fact]
    public async Task A_checked_account_holds_until_the_partner_changes_it()
    {
        using var admin = await AdminAsync("super");
        var (partner, userId, requestId) = await RequestAsync(DocumentOwner.Restaurant);
        partner.Dispose();
        await using var catalog = CatalogDbContext.Create(fx.AppConnection);
        var restaurantId = await catalog.Restaurants.Where(row => row.ManagerUserId == userId).Select(row => row.Id).SingleAsync(Ct);
        var path = $"{Accounts}/restaurants/{restaurantId}";
        var beneficiary = new PayoutBeneficiary(PayoutBeneficiaryKind.Restaurant, restaurantId);

        var before = await OnboardingTestData.JsonAsync(await admin.Client.GetAsync(path, Ct), HttpStatusCode.OK, Ct);
        before.GetProperty("verified").GetBoolean().ShouldBeFalse();
        before.GetProperty("shebaMasked").GetString().ShouldBe(OnboardingTestData.MaskedSheba);

        using var reveal = await admin.Client.PostAsync(path + "/reveal", null, Ct);
        reveal.Headers.CacheControl!.NoStore.ShouldBeTrue();
        reveal.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await reveal.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("value").GetString().ShouldBe(OnboardingTestData.ValidSheba);
        (await AuditAsync(restaurantId)).Action.ShouldBe("payout.account.revealed");

        using var other = await VerifyAsync(admin, path, NewAccount, admin.Password);
        await ProblemAsync(other, HttpStatusCode.Conflict, "PAYOUT_ACCOUNT_CHANGED");
        using var wrong = await VerifyAsync(admin, path, OnboardingTestData.ValidSheba, "not-the-password");
        await ProblemAsync(wrong, HttpStatusCode.BadRequest, "CONFIRM_PASSWORD_INVALID");
        (await CurrentAsync(beneficiary)).ShouldBeNull();

        using var verified = await VerifyAsync(admin, path, OnboardingTestData.ValidSheba, admin.Password);
        var raw = await verified.Content.ReadAsStringAsync(Ct);
        verified.StatusCode.ShouldBe(HttpStatusCode.OK, raw);
        raw.ShouldNotContain(OnboardingTestData.ValidSheba);
        JsonDocument.Parse(raw).RootElement.GetProperty("holderName").GetString().ShouldBe(Holder);
        var account = (await CurrentAsync(beneficiary)).ShouldNotBeNull();

        using var approved = await DecideAsync(admin, requestId, new { decision = "APPROVE", reason = Reason, password = admin.Password });
        approved.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await CurrentAsync(beneficiary)).ShouldBeNull();
        await using var scope = fx.Api.Services.CreateAsyncScope();
        (await scope.ServiceProvider.GetRequiredService<IPayoutAccounts>().FindAsync(account, Ct))!.Sheba.ShouldBe(OnboardingTestData.ValidSheba);

        await using var onboarding = OnboardingDbContext.Create(fx.AppConnection);
        var stored = await onboarding.Database.SqlQuery<string>(
            $"SELECT sheba AS \"Value\" FROM onboarding.payout_accounts WHERE id = {account}").SingleAsync(Ct);
        stored.ShouldStartWith("v1.");
        var log = string.Join("\n", fx.Api.Logs.Events.Select(entry => entry.RenderMessage() + " " + string.Join(' ', entry.Properties.Values)));
        log.ShouldNotContain(OnboardingTestData.ValidSheba);
        log.ShouldNotContain(Holder);
    }

    [Fact]
    public async Task A_fleet_takes_the_checked_account_and_a_courier_is_found_by_its_list_id()
    {
        using var admin = await AdminAsync("super");
        var (partner, userId, _) = await RequestAsync(DocumentOwner.Courier);
        partner.Dispose();
        await using var db = OnboardingDbContext.Create(fx.AppConnection);
        var fleet = Fleet.Create("Test Fleet", FleetType.Taxi, Ids.New(), TimeProvider.System.GetUtcNow()).Value;
        db.Fleets.Add(fleet);
        await db.SaveChangesAsync(Ct);
        var courierId = await db.Couriers.Where(row => row.UserId == userId).Select(row => row.Id).SingleAsync(Ct);

        using var missing = await admin.Client.PostAsync($"{Accounts}/fleets/{fleet.Id}/reveal", null, Ct);
        await ProblemAsync(missing, HttpStatusCode.Conflict, "PAYOUT_ACCOUNT_MISSING");
        using var fleetCheck = await VerifyAsync(admin, $"{Accounts}/fleets/{fleet.Id}", NewAccount, admin.Password);
        fleetCheck.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var courierCheck = await VerifyAsync(admin, $"{Accounts}/couriers/{courierId}", OnboardingTestData.ValidSheba, admin.Password);
        courierCheck.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await CurrentAsync(new PayoutBeneficiary(PayoutBeneficiaryKind.Fleet, fleet.Id))).ShouldNotBeNull();
        (await CurrentAsync(new PayoutBeneficiary(PayoutBeneficiaryKind.Courier, userId))).ShouldNotBeNull();
        (await db.Fleets.AsNoTracking().SingleAsync(row => row.Id == fleet.Id, Ct)).Sheba.ShouldBe(NewAccount);
    }

    [Fact]
    public async Task Only_a_super_admin_may_read_reveal_or_check_an_account()
    {
        using var city = await AdminAsync("city", Ids.New());
        using var customer = await fx.SignedInAsync();
        using var anonymous = fx.Api.Client();
        var path = $"{Accounts}/restaurants/{Ids.New()}";
        foreach (var (client, expected) in new[] { (city.Client, HttpStatusCode.Forbidden), (customer, HttpStatusCode.Forbidden), (anonymous, HttpStatusCode.Unauthorized) })
        {
            (await client.GetAsync(path, Ct)).StatusCode.ShouldBe(expected);
            (await client.PostAsync(path + "/reveal", null, Ct)).StatusCode.ShouldBe(expected);
            (await PutAsync(client, path, NewAccount, city.Password)).StatusCode.ShouldBe(expected);
        }

        using var super = await AdminAsync("super");
        await ProblemAsync(await super.Client.GetAsync(path, Ct), HttpStatusCode.NotFound, "NOT_FOUND");
        await ProblemAsync(await super.Client.GetAsync($"{Accounts}/others/{Ids.New()}", Ct), HttpStatusCode.UnprocessableEntity, "VALIDATION_FAILED");
    }

    [Fact]
    public async Task A_copied_account_number_is_audited_and_never_kept_for_replay()
    {
        var restaurantId = Ids.New();
        var account = PayoutAccount.Verify(new PayoutBeneficiary(PayoutBeneficiaryKind.Restaurant, restaurantId),
            Sheba.Create(NewAccount).Value, Holder, Ids.New(), Reason, TimeProvider.System.GetUtcNow());
        await using (var onboarding = OnboardingDbContext.Create(fx.AppConnection))
        {
            onboarding.PayoutAccounts.Add(account);
            await onboarding.SaveChangesAsync(Ct);
        }

        var city = Ids.New();
        var statement = FrozenRestaurantStatement.Freeze(restaurantId, city, "Synthetic restaurant", Ids.New(),
            TimeProvider.System.GetUtcNow(), "Period approved", [new FrozenOrder(Ids.New(), 100_000, 0, 100_000, 0, 0, 0)], 0);
        statement.UsePayoutAccount(account.Id);
        await using (var finance = FinanceDbContext.Create(fx.AppConnection))
        {
            finance.Statements.Add(statement);
            await finance.SaveChangesAsync(Ct);
        }

        var (signedIn, adminId) = await Payments.AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, "payments.manage");
        using var admin = signedIn;
        Assignments()[adminId.ToString()] = Assignment("super", null, adminId);
        var key = Ids.New().ToString();
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/v1/admin/settlements/{statement.Id}/copy")
            {
                Content = JsonContent.Create(new { field = "SHEBA" }),
            };
            request.Headers.Add("Idempotency-Key", key);
            using var copied = await admin.SendAsync(request, Ct);
            copied.Headers.CacheControl!.NoStore.ShouldBeTrue();
            (await OnboardingTestData.JsonAsync(copied, HttpStatusCode.OK, Ct)).GetProperty("value").GetString().ShouldBe(NewAccount);
        }

        await using var platform = PlatformDbContext.Create(fx.AppConnection);
        (await platform.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM platform.idempotency_keys WHERE key = {key}").SingleAsync(Ct)).ShouldBe(0);
        await using var identity = IdentityDbContext.Create(fx.AppConnection);
        var target = statement.Id.ToString();
        (await identity.AuditEntries.CountAsync(row => row.TargetId == target && row.Action == "restaurant.settlement.sheba.copied", Ct)).ShouldBe(2);
    }

    private async Task<Guid?> CurrentAsync(PayoutBeneficiary beneficiary)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IPayoutAccounts>().CurrentAsync(beneficiary, Ct);
    }

    private static Task<HttpResponseMessage> VerifyAsync(SignedInAdmin admin, string path, string sheba, string password)
        => PutAsync(admin.Client, path, sheba, password);

    private static async Task<HttpResponseMessage> PutAsync(HttpClient client, string path, string sheba, string password)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path)
        {
            Content = JsonContent.Create(new { sheba, holderName = Holder, reason = Reason, password }),
        };
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        return await client.SendAsync(request, Ct);
    }
}
