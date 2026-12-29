using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain.Finance;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class CourierFinanceEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Earnings = "/v1/c/earnings";
    private const string Settlements = "/v1/c/settlements";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Period_stats_use_only_the_couriers_completed_jobs_and_actual_cash()
    {
        var (session, courierId) = await SignInAsync();
        using var courier = session;
        var (otherSession, otherCourierId) = await SignInAsync();
        using var other = otherSession;
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var db = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
        var current = Delivered(courierId, now, 12_000, 52_000);
        var older = Delivered(courierId, now.AddDays(-40), 80_000);
        var beforeSettlement = Delivered(courierId, now.AddDays(-60), 80_000, 10_000);
        var fleetJob = Delivered(courierId, now, 2_000, 6_000, Ids.New());
        var otherJob = Delivered(otherCourierId, now, 10_000, 33_000);
        var opened = DeliveryJob.Open(Ids.New(), false, 0, 30_000, now);
        var start = DateOnly.FromDateTime(now.UtcDateTime.AddDays(-61));
        var paid = CourierSettlement.Pending(courierId, false, start, 70_000, "4210");
        paid.RecordPayment(now.AddDays(-50));
        var pending = CourierSettlement.Pending(courierId, false, start.AddDays(21), 80_000, "4220");
        var otherPayout = CourierSettlement.Pending(otherCourierId, false, start, 57_000, "1111");

        db.DeliveryJobs.AddRange(current, older, beforeSettlement, fleetJob, otherJob, opened);
        db.CourierSettlements.AddRange(paid, pending, otherPayout);
        db.CourierSettlementDeliveries.AddRange(new(beforeSettlement.Id, paid.Id), new(older.Id, pending.Id));
        await db.SaveChangesAsync(Ct);

        var earnings = await GetAsync(courier, Earnings + "?period=today");
        earnings.GetProperty("period").GetString().ShouldBe("today");
        earnings.GetProperty("total").GetInt64().ShouldBe(14_000);
        earnings.GetProperty("trips").GetInt32().ShouldBe(2);
        earnings.GetProperty("hours").GetDecimal().ShouldBe(2m);
        earnings.GetProperty("avg").GetInt64().ShouldBe(7_000);
        earnings.GetProperty("balance").GetInt64().ShouldBe(40_000);
        earnings.GetProperty("cashHeld").GetInt64().ShouldBe(58_000);
        earnings.GetProperty("loghmechiOwes").GetInt64().ShouldBe(92_000);
        earnings.GetProperty("chart").EnumerateArray().Sum(point => point.GetProperty("amount").GetInt64()).ShouldBe(14_000);

        var cashReader = scope.ServiceProvider.GetRequiredService<ICourierCashReader>();
        (await cashReader.CashHeldAsync(courierId, now, Ct)).ShouldBe(58_000L);

        var monthly = (await GetAsync(courier, Earnings + "?period=month")).GetProperty("chart").EnumerateArray().ToArray();
        monthly.Length.ShouldBeInRange(1, 5);
        monthly.Sum(point => point.GetProperty("amount").GetInt64()).ShouldBe(14_000);

        var settlements = (await GetAsync(courier, Settlements)).EnumerateArray().ToArray();
        settlements.Select(row => row.GetProperty("id").GetGuid()).ShouldBe([pending.Id, paid.Id]);
        settlements[0].GetProperty("status").GetString().ShouldBe("pending");
        settlements[1].GetProperty("status").GetString().ShouldBe("paid");
        settlements[1].GetProperty("shebaMasked").GetString().ShouldBe("\u2022\u2022\u2022\u20224210");
        var others = (await GetAsync(other, Settlements)).EnumerateArray();
        others.Single().GetProperty("id").GetGuid().ShouldBe(otherPayout.Id);
    }

    [Fact]
    public async Task Both_routes_require_a_courier_session_and_earnings_validates_the_period()
    {
        using var anonymous = fx.Api.CreateClient();
        using var earnings = await anonymous.GetAsync(Earnings, Ct);
        using var settlements = await anonymous.GetAsync(Settlements, Ct);
        earnings.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        settlements.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var courier = await fx.CourierSignedInAsync();
        using var invalid = await courier.GetAsync(Earnings + "?period=year", Ct);
        invalid.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await GetAsync(courier, Earnings)).GetProperty("period").GetString().ShouldBe("week");
    }

    private async Task<(HttpClient Client, Guid UserId)> SignInAsync()
    {
        var phone = ApiStackFixture.NewPhone();
        var (client, _) = await new OnboardingTestData(fx).CourierSignInAsync(phone, Ct);
        return (client, await new CatalogTestData(fx).UserIdOfAsync(phone, Ct));
    }

    private static DeliveryJob Delivered(Guid courier, DateTimeOffset at, long earn, long? cash = null, Guid? fleet = null)
    {
        var opened = at.AddHours(-1);
        var job = DeliveryJob.Open(Ids.New(), cash.HasValue, cash is null ? 0 : cash.Value + 1_000, earn, opened);
        job.MirrorOrderStatus("READY");
        var offer = job.StartWave([courier], opened, TimeSpan.FromMinutes(3)).Single();
        job.Accept(offer.Id, courier, opened).IsSuccess.ShouldBeTrue();
        job.RestoreFleet(fleet);
        Guid[] checklist = [Ids.New()];
        job.Advance(DeliveryStage.Pickup, [], checklist, "READY", opened.AddMinutes(10)).IsSuccess.ShouldBeTrue();
        job.Advance(DeliveryStage.ToCust, checklist, checklist, "READY", opened.AddMinutes(15)).IsSuccess.ShouldBeTrue();
        job.Advance(DeliveryStage.Handover, [], checklist, "ON_THE_WAY", opened.AddMinutes(50)).IsSuccess.ShouldBeTrue();
        job.Deliver(courier, cash, at).IsSuccess.ShouldBeTrue();
        return job;
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }
}
