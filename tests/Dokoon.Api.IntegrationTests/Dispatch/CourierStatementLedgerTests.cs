using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class CourierStatementLedgerTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    private static readonly DateOnly PeriodStart = new(2026, 12, 12);
    private static readonly DateTimeOffset Completed = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Frozen = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Courier_export_uses_persisted_amounts_and_status_filter()
    {
        await using var scope = fixture.Api.Services.CreateAsyncScope();
        var ordering = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var dispatch = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
        var ledger = scope.ServiceProvider.GetRequiredService<ICourierStatementLedger>();
        var city = Ids.New();
        var courier = Ids.New();
        var actor = Ids.New();
        var order = OrderInCity("90730111", city);
        ordering.Orders.Add(order);
        await ordering.SaveChangesAsync(Ct);
        dispatch.DeliveryJobs.Add(Delivered(order.Id, courier, null, 12_000, 4_000));
        await dispatch.SaveChangesAsync(Ct);
        var frozen = await ledger.FreezeAsync(new CourierStatementFreeze(courier, false, city, PeriodStart, actor, Frozen, "Closed settlement period"), Ct);
        frozen.IsSuccess.ShouldBeTrue();

        var (signedIn, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fixture, Ct, "payments.manage");
        using var identity = signedIn;
        using var host = fixture.CreatePaymentApi(configureServices: services => services.AddSingleton<IAdminCityScope>(new Scope(city)));
        using var admin = host.Client();
        admin.DefaultRequestHeaders.Authorization = identity.DefaultRequestHeaders.Authorization;
        var url = $"/v1/admin/exports/settlements-courier?q={courier}&filters%5Bstatus%5D=";
        var pending = await admin.GetFromJsonAsync<JsonElement>($"{url}PENDING", Ct);
        var row = pending.GetProperty("rows").EnumerateArray().ShouldHaveSingleItem();
        row[1].GetString().ShouldBe("PENDING");
        row[2].GetInt64().ShouldBe(12_000);
        row[3].GetInt64().ShouldBe(4_000);
        row[4].GetInt64().ShouldBe(8_000);
        row[7].ValueKind.ShouldBe(JsonValueKind.Null);
        var paid = await admin.GetFromJsonAsync<JsonElement>($"{url}PAID", Ct);
        paid.GetProperty("rows").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Freeze_separates_own_work_from_fleet_work_and_confirms_only_the_requested_city_version()
    {
        await using var scope = fixture.Api.Services.CreateAsyncScope();
        var ordering = scope.ServiceProvider.GetRequiredService<OrderingDbContext>();
        var dispatch = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
        var ledger = scope.ServiceProvider.GetRequiredService<ICourierStatementLedger>();
        var city = Ids.New();
        var outside = Ids.New();
        var courier = Ids.New();
        var fleet = Ids.New();
        var actor = Ids.New();
        var ownOrder = OrderInCity("90730101", city);
        var fleetOrder = OrderInCity("90730102", city);
        var outsideOrder = OrderInCity("90730103", outside);
        ordering.Orders.AddRange(ownOrder, fleetOrder, outsideOrder);
        await ordering.SaveChangesAsync(Ct);
        dispatch.DeliveryJobs.AddRange(
            Delivered(ownOrder.Id, courier, null, 12_000, 4_000),
            Delivered(fleetOrder.Id, courier, fleet, 20_000, 5_000),
            Delivered(outsideOrder.Id, courier, null, 50_000, 0));
        await dispatch.SaveChangesAsync(Ct);

        var request = new CourierStatementFreeze(courier, false, city, PeriodStart, actor, Frozen, "Closed settlement period");
        await using var competing = fixture.Api.Services.CreateAsyncScope();
        var competitor = competing.ServiceProvider.GetRequiredService<ICourierStatementLedger>();
        var results = await Task.WhenAll(ledger.FreezeAsync(request, Ct), competitor.FreezeAsync(request, Ct));
        var own = results.Where(result => result.IsSuccess).ShouldHaveSingleItem().Value;
        results.Where(result => result.IsFailure).ShouldHaveSingleItem().Error.Code.ShouldBe("STATEMENT_ALREADY_FROZEN");
        var team = (await ledger.FreezeAsync(request with { BeneficiaryId = fleet, IsFleet = true }, Ct)).Value;
        own.Amount.ShouldBe(8_000);
        team.Amount.ShouldBe(15_000);
        own.DeliveryCount.ShouldBe(1);
        team.DeliveryCount.ShouldBe(1);
        (await ledger.FreezeAsync(request, Ct)).Error.Code.ShouldBe("STATEMENT_ALREADY_FROZEN");
        (await ledger.ListAsync(city, "pending", courier.ToString(), 1, 20, Ct)).Items
            .ShouldHaveSingleItem().Id.ShouldBe(own.Id);
        (await ledger.FindAsync(own.Id, outside, Ct)).ShouldBeNull();
        (await ledger.ConfirmPaidAsync(own.Id, outside, actor, Frozen, "Recorded externally", Ct))
            .Error.Code.ShouldBe(CommonErrors.NotFound.Code);

        var paid = (await ledger.ConfirmPaidAsync(own.Id, city, actor, Frozen, "Recorded externally", Ct)).Value;
        paid.Id.ShouldBe(own.Id);
        paid.Amount.ShouldBe(own.Amount);
        paid.PaidAt.ShouldBe(Frozen);
        (await ledger.FindAsync(team.Id, city, Ct))!.PaidAt.ShouldBeNull();

        var lateOrder = OrderInCity("90730104", city);
        ordering.Orders.Add(lateOrder);
        await ordering.SaveChangesAsync(Ct);
        dispatch.DeliveryJobs.Add(Delivered(lateOrder.Id, courier, null, 10_000, 0));
        await dispatch.SaveChangesAsync(Ct);

        var late = (await ledger.FreezeAsync(request with { Now = Frozen.AddMinutes(1) }, Ct)).Value;
        late.Id.ShouldNotBe(own.Id);
        late.Amount.ShouldBe(10_000);
        late.DeliveryCount.ShouldBe(1);
        (await ledger.FindAsync(own.Id, city, Ct))!.Amount.ShouldBe(8_000);
        (await ledger.FreezeAsync(request, Ct)).Error.Code.ShouldBe("STATEMENT_ALREADY_FROZEN");
    }

    [Theory]
    [InlineData("2026-12-13", "2026-12-25T12:00:00Z")] // Not the first day of a period.
    [InlineData("2026-12-19", "2026-12-28T12:00:00Z")] // A Saturday: the former weekly period.
    [InlineData("2026-12-12", "2026-12-21T20:29:59Z")] // One second before the period closes in Tehran.
    public async Task Only_a_closed_period_that_starts_after_day_10_20_or_30_can_be_frozen(string start, string now)
    {
        await using var scope = fixture.Api.Services.CreateAsyncScope();
        var ledger = scope.ServiceProvider.GetRequiredService<ICourierStatementLedger>();

        var result = await ledger.FreezeAsync(new CourierStatementFreeze(Ids.New(), false, Ids.New(),
            DateOnly.Parse(start, CultureInfo.InvariantCulture), Ids.New(), DateTimeOffset.Parse(now, CultureInfo.InvariantCulture),
            "Closed settlement period"), Ct);

        result.Error.Code.ShouldBe("STATEMENT_INVALID");
    }

    private static Order OrderInCity(string number, Guid city)
    {
        var location = GeoPoint.Create(35, 51).Value;
        return Order.Place(new OrderPlacement(number, Ids.New(), Ids.New(), "Test Kitchen", location, 12m,
            new OrderAddress(Ids.New(), "Home", "Example Street 1", null, null, location, city), "Recipient",
            "09125432110", "self", [new OrderLine(Ids.New(), "Pizza", 1, 100_000, 100_000, [])], 100_000L,
            20_000L, 0L, 120_000L, 20, 30, null, Completed, Completed.AddMinutes(5)));
    }

    private static DeliveryJob Delivered(Guid order, Guid courier, Guid? fleet, long earn, long cash)
    {
        var opened = Completed.AddHours(-1);
        var job = DeliveryJob.Open(order, cash > 0, cash, earn, opened);
        job.MirrorOrderStatus("READY");
        var offer = job.StartWave([courier], opened, TimeSpan.FromMinutes(3)).Single();
        job.Accept(offer.Id, courier, opened).IsSuccess.ShouldBeTrue();
        job.AnnounceAssignment(Ids.New(), opened, fleet, "Courier", string.Empty);
        var checklist = new[] { Ids.New() };
        job.Advance(DeliveryStage.Pickup, [], checklist, "READY", opened.AddMinutes(10)).IsSuccess.ShouldBeTrue();
        job.Advance(DeliveryStage.ToCust, checklist, checklist, "READY", opened.AddMinutes(15)).IsSuccess.ShouldBeTrue();
        job.Advance(DeliveryStage.Handover, [], checklist, "ON_THE_WAY", opened.AddMinutes(50)).IsSuccess.ShouldBeTrue();
        job.Deliver(courier, cash, Completed).IsSuccess.ShouldBeTrue();
        return job;
    }

    private sealed class Scope(Guid cityId) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(cityId));
    }
}
