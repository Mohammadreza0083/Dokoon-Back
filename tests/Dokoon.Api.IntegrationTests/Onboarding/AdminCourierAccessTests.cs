using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Onboarding;

public sealed class AdminCourierAccessTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Shared_registration_queue_pages_couriers_and_denies_outside_city_details()
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OnboardingDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var city = Ids.New();
        var outsideCity = Ids.New();
        var within = Independent("Local shared registration", now, approve: false);
        var outside = Independent("Outside shared registration", now, approve: false);
        within.AssignCity(city);
        outside.AssignCity(outsideCity);
        db.Couriers.AddRange(within, outside);
        await db.SaveChangesAsync(Ct);

        var (signedIn, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fx, Ct, "partners.review");
        using var actor = signedIn;
        using var host = fx.CreatePaymentApi(configureServices: services =>
            services.AddSingleton<IAdminCityScope>(new RegistrationScope(city)));
        using var admin = host.Client();
        admin.DefaultRequestHeaders.Authorization = actor.DefaultRequestHeaders.Authorization;

        var page = await admin.GetFromJsonAsync<JsonElement>(
            $"/v1/admin/registration-requests?kind=COURIER&cityId={outsideCity}&q=shared%20registration", Ct);
        page.GetProperty("total").GetInt32().ShouldBe(1);
        var item = page.GetProperty("items")[0];
        item.GetProperty("kind").GetString().ShouldBe("COURIER");
        item.GetProperty("id").GetGuid().ShouldBe(within.Id);

        var detail = await admin.GetFromJsonAsync<JsonElement>($"/v1/admin/registration-requests/{within.Id}", Ct);
        detail.GetProperty("documents").GetArrayLength().ShouldBe(0);
        using var other = await admin.GetAsync($"/v1/admin/registration-requests/{outside.Id}", Ct);
        other.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task City_scoped_reads_use_the_fleets_city_and_never_return_other_or_unassigned_couriers()
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OnboardingDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var city = Ids.New();
        var otherCity = Ids.New();
        var fleet = Fleet.Create("Courier fleet", FleetType.Taxi, Ids.New(), now).Value;
        fleet.AssignCity(city);
        var within = Courier.AddToFleet(Ids.New(), fleet.Id, "Fleet courier match", VehicleType.Car, now).Value;
        var outside = Independent("Independent courier match", now);
        outside.AssignCity(otherCity);
        var unassigned = Independent("Unassigned courier match", now);
        db.Fleets.Add(fleet);
        db.Couriers.AddRange(within, outside, unassigned);
        await db.SaveChangesAsync(Ct);

        var store = scope.ServiceProvider.GetRequiredService<IAdminCourierStore>();
        var (items, count) = await store.ListAsync(city, "courier match", "online", [within.UserId, outside.UserId], 0, 20, Ct);
        count.ShouldBe(1);
        items.Single().Courier.Id.ShouldBe(within.Id);
        items.Single().CityId.ShouldBe(city);
        (await store.GetAsync(outside.Id, city, tracked: true, Ct)).ShouldBeNull();
        (await store.GetAsync(unassigned.Id, city, tracked: false, Ct)).ShouldBeNull();

        var roster = scope.ServiceProvider.GetRequiredService<ICityCourierRoster>();
        (await roster.ApprovedUserIdsAsync(city, Ct)).ShouldHaveSingleItem().ShouldBe(within.UserId);

        within.Suspend(now).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
        (await scope.ServiceProvider.GetRequiredService<ICourierDirectory>().CanWorkAsync(within.UserId, Ct)).ShouldBeFalse();
        (await roster.ApprovedUserIdsAsync(city, Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Operational_reads_limit_fleets_and_expiring_documents_to_the_assigned_city()
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OnboardingDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var city = Ids.New();
        var otherCity = Ids.New();
        var withinFleet = Fleet.Create("Local fleet", FleetType.Taxi, Ids.New(), now).Value;
        var outsideFleet = Fleet.Create("Outside fleet", FleetType.Taxi, Ids.New(), now).Value;
        withinFleet.AssignCity(city);
        outsideFleet.AssignCity(otherCity);
        var within = Independent("Local courier", now);
        var outside = Independent("Outside courier", now);
        within.AssignCity(city);
        outside.AssignCity(otherCity);
        var document = PartnerDocument.Submit(within.UserId, DocumentOwner.Courier, Ids.New(), Ids.New(), now);
        var outsideDocument = PartnerDocument.Submit(outside.UserId, DocumentOwner.Courier, Ids.New(), Ids.New(), now);
        var expired = PartnerDocument.Submit(within.UserId, DocumentOwner.Courier, Ids.New(), Ids.New(), now);
        document.Approve(today.AddDays(1));
        outsideDocument.Approve(today.AddDays(1));
        expired.Approve(today.AddDays(-1));
        db.Fleets.AddRange(withinFleet, outsideFleet);
        db.Couriers.AddRange(within, outside);
        db.PartnerDocuments.AddRange(document, outsideDocument, expired);
        await db.SaveChangesAsync(Ct);

        var store = scope.ServiceProvider.GetRequiredService<IAdminCourierReviewStore>();
        var fleets = await store.FleetPageAsync(city, null, 20, Ct);
        fleets.ShouldHaveSingleItem().Id.ShouldBe(withinFleet.Id);
        var documents = await store.DocumentExpirationPageAsync(city, today, today.AddDays(7), null, 20, Ct);
        documents.ShouldHaveSingleItem().CourierId.ShouldBe(within.Id);
    }

    [Theory]
    [InlineData("/v1/admin/couriers")]
    [InlineData("/v1/admin/couriers/document-expirations")]
    [InlineData("/v1/admin/fleets")]
    public async Task Admin_courier_reads_refuse_anonymous_and_courier_sessions(string route)
    {
        using var anonymous = fx.Api.CreateClient();
        using var noSession = await anonymous.GetAsync(route, Ct);
        noSession.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var courier = await fx.CourierSignedInAsync();
        using var wrongAudience = await courier.GetAsync(route, Ct);
        wrongAudience.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static Courier Independent(string name, DateTimeOffset at, bool approve = true)
    {
        var registration = new IndependentCourierRegistration(name, NationalId.Create("1234567891").Value, "12\u062834567",
            VehicleType.Car, Sheba.Create("IR890000000000000012344567").Value);
        var courier = Courier.RegisterIndependent(Ids.New(), registration, at).Value;
        if (approve)
        {
            courier.Approve(at).IsSuccess.ShouldBeTrue();
        }
        return courier;
    }

    private sealed class RegistrationScope(Guid cityId) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(cityId));
    }
}
