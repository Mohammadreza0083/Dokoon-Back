using System.Net;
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

        within.Suspend(now).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(Ct);
        (await scope.ServiceProvider.GetRequiredService<ICourierDirectory>().CanWorkAsync(within.UserId, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Admin_courier_reads_refuse_anonymous_and_courier_sessions()
    {
        using var anonymous = fx.Api.CreateClient();
        using var noSession = await anonymous.GetAsync("/v1/admin/couriers", Ct);
        noSession.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var courier = await fx.CourierSignedInAsync();
        using var wrongAudience = await courier.GetAsync("/v1/admin/couriers", Ct);
        wrongAudience.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static Courier Independent(string name, DateTimeOffset at)
    {
        var registration = new IndependentCourierRegistration(name, NationalId.Create("1234567891").Value, "AB-1234",
            VehicleType.Car, Sheba.Create("IR890000000000000012344567").Value);
        var courier = Courier.RegisterIndependent(Ids.New(), registration, at).Value;
        courier.Approve(at).IsSuccess.ShouldBeTrue();
        return courier;
    }
}
