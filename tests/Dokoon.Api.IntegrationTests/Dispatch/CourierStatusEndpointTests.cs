using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Onboarding;
using Dokoon.Modules.Dispatch.Infrastructure.Persistence;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Dispatch;

public sealed class CourierStatusEndpointTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string StatusPath = "/v1/c/status";
    private const string LocationPath = "/v1/c/location";
    private const double Lat = 35.71234567;
    private const double Lng = 51.45678912;
    private readonly OnboardingTestData _onboarding = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private TimeProvider Clock => fx.Api.Services.GetRequiredService<TimeProvider>();

    [Fact]
    public async Task Approved_courier_can_go_online()
    {
        var (session, _) = await IndependentCourierAsync(approved: true);
        using var courier = session;

        using var response = await courier.PutAsJsonAsync(StatusPath, new { online = true }, Ct);

        var body = await OnboardingTestData.JsonAsync(response, HttpStatusCode.OK, Ct);
        body.GetProperty("online").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Pending_courier_cannot_go_online()
    {
        var (session, _) = await IndependentCourierAsync(approved: false);
        using var courier = session;

        using var response = await courier.PutAsJsonAsync(StatusPath, new { online = true }, Ct);

        await ExpectProblemAsync(response, HttpStatusCode.Forbidden, "COURIER_NOT_ALLOWED");
    }

    [Fact]
    public async Task Inactive_fleet_driver_cannot_go_online()
    {
        var phone = ApiStackFixture.NewPhone();
        using var provisioned = await fx.SignedInAsync(phone: phone);
        await _onboarding.ResetOtpResendWindowAsync(phone, Ct);
        var userId = await new CatalogTestData(fx).UserIdOfAsync(phone, Ct);
        var now = Clock.GetUtcNow();
        var fleet = Fleet.Create("Test Fleet", FleetType.Taxi, Ids.New(), now).Value;
        var driver = fleet.AddDriver(userId, "Test Driver", VehicleType.Car, null, 0, now).Value;
        await using var onboarding = OnboardingDbContext.Create(fx.AppConnection);
        onboarding.Fleets.Add(fleet);
        onboarding.Couriers.Add(driver);
        await onboarding.SaveChangesAsync(Ct);

        var (session, signedIn) = await _onboarding.CourierSignInAsync(phone, Ct);
        using var courier = session;
        signedIn.GetProperty("status").GetString().ShouldBe("approved");
        // Preserve the session so this request exercises the work-eligibility check before revocation.
        (await onboarding.Couriers.Where(row => row.UserId == userId)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.IsActiveInFleet, false), Ct)).ShouldBe(1);

        using var response = await courier.PutAsJsonAsync(StatusPath, new { online = true }, Ct);

        await ExpectProblemAsync(response, HttpStatusCode.Forbidden, "COURIER_NOT_ALLOWED");
    }

    [Fact]
    public async Task Courier_with_active_job_cannot_go_offline()
    {
        var (session, userId) = await IndependentCourierAsync(approved: true);
        using var courier = session;
        await GoOnlineAsync(courier);
        await SeedActiveJobAsync(userId);

        using var response = await courier.PutAsJsonAsync(StatusPath, new { online = false }, Ct);

        await ExpectProblemAsync(response, HttpStatusCode.Conflict, "ACTIVE_ORDER");
    }

    [Fact]
    public async Task Customer_session_cannot_set_courier_status()
    {
        using var customer = await fx.SignedInAsync();

        using var response = await customer.PutAsJsonAsync(StatusPath, new { online = true }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Setting_courier_status_requires_a_session()
    {
        using var anonymous = fx.Api.Client();

        using var response = await anonymous.PutAsJsonAsync(StatusPath, new { online = true }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Online_courier_location_is_persisted_with_the_reported_timestamp()
    {
        var (session, userId) = await IndependentCourierAsync(approved: true);
        using var courier = session;
        await GoOnlineAsync(courier);
        var at = DateTimeOffset.FromUnixTimeSeconds(Clock.GetUtcNow().AddSeconds(-15).ToUnixTimeSeconds());

        using var response = await courier.PostAsJsonAsync(LocationPath, new { lat = Lat, lng = Lng, at }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var stored = await ReadLocationAsync(userId);
        stored.Lat.ShouldBe(Lat, 0.000000001);
        stored.Lng.ShouldBe(Lng, 0.000000001);
        stored.Srid.ShouldBe(4326);
        stored.LocatedAt.ShouldBe(at);
    }

    [Fact]
    public async Task Offline_courier_without_a_job_cannot_report_location()
    {
        var (session, _) = await IndependentCourierAsync(approved: true);
        using var courier = session;
        await GoOnlineAsync(courier);
        using var offline = await courier.PutAsJsonAsync(StatusPath, new { online = false }, Ct);
        offline.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var response = await courier.PostAsJsonAsync(LocationPath, new { lat = Lat, lng = Lng }, Ct);

        await ExpectProblemAsync(response, HttpStatusCode.Conflict, "NOT_ONLINE");
    }

    [Fact]
    public async Task Second_location_report_in_three_seconds_is_rate_limited()
    {
        var (session, _) = await IndependentCourierAsync(approved: true);
        using var courier = session;
        await GoOnlineAsync(courier);
        var firstReportAt = Clock.GetTimestamp();

        using var first = await courier.PostAsJsonAsync(LocationPath, new { lat = Lat, lng = Lng }, Ct);
        var elapsedBeforeSecond = Clock.GetElapsedTime(firstReportAt);
        using var second = await courier.PostAsJsonAsync(LocationPath, new { lat = Lat + 0.01, lng = Lng }, Ct);

        elapsedBeforeSecond.ShouldBeLessThan(TimeSpan.FromSeconds(3));
        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        second.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Location_coordinates_are_absent_from_rendered_and_structured_logs()
    {
        var (session, _) = await IndependentCourierAsync(approved: true);
        using var courier = session;
        await GoOnlineAsync(courier);

        using var response = await courier.PostAsJsonAsync(LocationPath, new { lat = Lat, lng = Lng }, Ct);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var logs = string.Join('\n', fx.Api.Logs.Events.Select(entry => entry.RenderMessage(CultureInfo.InvariantCulture)
            + " " + string.Join(' ', entry.Properties.Values) + " " + entry.Exception));
        logs.ShouldNotContain(Lat.ToString(CultureInfo.InvariantCulture));
        logs.ShouldNotContain(Lng.ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(-90.01, 51, "lat")]
    [InlineData(90.01, 51, "lat")]
    [InlineData(35, -180.01, "lng")]
    [InlineData(35, 180.01, "lng")]
    public async Task Out_of_bounds_coordinates_return_422(double lat, double lng, string field)
    {
        var (session, _) = await IndependentCourierAsync(approved: true);
        using var courier = session;
        await GoOnlineAsync(courier);

        using var response = await courier.PostAsJsonAsync(LocationPath, new { lat, lng }, Ct);

        await ExpectValidationAsync(response, field);
    }

    [Theory]
    [InlineData(-310)]
    [InlineData(40)]
    public async Task Reported_timestamp_outside_the_allowed_window_returns_422(int seconds)
    {
        var (session, _) = await IndependentCourierAsync(approved: true);
        using var courier = session;
        await GoOnlineAsync(courier);
        var at = Clock.GetUtcNow().AddSeconds(seconds);

        using var response = await courier.PostAsJsonAsync(LocationPath, new { lat = Lat, lng = Lng, at }, Ct);

        await ExpectValidationAsync(response, "at");
    }

    [Fact]
    public async Task Omitted_reported_timestamp_uses_server_time()
    {
        var (session, userId) = await IndependentCourierAsync(approved: true);
        using var courier = session;
        await GoOnlineAsync(courier);
        var before = Clock.GetUtcNow();

        using var response = await courier.PostAsJsonAsync(LocationPath, new { lat = Lat, lng = Lng }, Ct);

        var after = Clock.GetUtcNow();
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var stored = await ReadLocationAsync(userId);
        // Postgres stores timestamps at microsecond precision.
        stored.LocatedAt.ShouldBeInRange(before.AddTicks(-10), after);
    }

    private async Task<(HttpClient Client, Guid UserId)> IndependentCourierAsync(bool approved)
    {
        var phone = ApiStackFixture.NewPhone();
        var (session, _) = await _onboarding.CourierSignInAsync(phone, Ct);
        var userId = await new CatalogTestData(fx).UserIdOfAsync(phone, Ct);
        var now = Clock.GetUtcNow();
        var registration = new IndependentCourierRegistration("Test Courier", NationalId.Create("1234567891").Value,
            "AB-12", VehicleType.Motorcycle, Sheba.Create(OnboardingTestData.ValidSheba).Value);
        var courier = Courier.RegisterIndependent(userId, registration, now).Value;
        if (approved)
        {
            courier.Approve(now).IsSuccess.ShouldBeTrue();
        }

        await using var onboarding = OnboardingDbContext.Create(fx.AppConnection);
        onboarding.Couriers.Add(courier);
        await onboarding.SaveChangesAsync(Ct);
        return (session, userId);
    }

    private static async Task GoOnlineAsync(HttpClient courier)
    {
        using var response = await courier.PutAsJsonAsync(StatusPath, new { online = true }, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private async Task SeedActiveJobAsync(Guid userId)
    {
        var jobId = Ids.New();
        var orderId = Ids.New();
        var now = Clock.GetUtcNow();
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();

        // Task 2 runs before the Task 3 offer and acceptance flow is implemented.
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);
        (await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dispatch.delivery_jobs
                (id, order_id, status, stage, courier_user_id, wave, order_status, cash_order, due_toman, earn_toman,
                 cash_mismatch, opened_at, assigned_at)
            VALUES ({jobId}, {orderId}, 'assigned', 'to_rest', {userId}, 1, 'READY', false, 0, 0, false, {now}, {now})
            """, Ct)).ShouldBe(1);
        (await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dispatch.courier_presence SET active_job_id = {jobId} WHERE user_id = {userId}
            """, Ct)).ShouldBe(1);
        await transaction.CommitAsync(Ct);
    }

    private async Task<StoredLocation> ReadLocationAsync(Guid userId)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DispatchDbContext>();
        return await db.Database.SqlQuery<StoredLocation>($"""
            SELECT ST_Y(location::geometry) AS "Lat", ST_X(location::geometry) AS "Lng",
                   ST_SRID(location::geometry) AS "Srid", located_at AS "LocatedAt"
            FROM dispatch.courier_presence
            WHERE user_id = {userId}
            """).SingleAsync(Ct);
    }

    private static async Task ExpectProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await OnboardingTestData.JsonAsync(response, status, Ct);
        body.GetProperty("code").GetString().ShouldBe(code);
    }

    private static async Task ExpectValidationAsync(HttpResponseMessage response, string field)
    {
        var problem = await OnboardingTestData.JsonAsync(response, HttpStatusCode.UnprocessableEntity, Ct);
        problem.GetProperty("details").GetProperty("fields").TryGetProperty(field, out _).ShouldBeTrue();
    }

    private sealed record StoredLocation(double Lat, double Lng, int Srid, DateTimeOffset LocatedAt);
}
