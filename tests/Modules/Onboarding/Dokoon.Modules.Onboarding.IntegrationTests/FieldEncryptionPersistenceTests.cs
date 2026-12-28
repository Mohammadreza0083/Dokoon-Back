using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Security;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dokoon.Modules.Onboarding.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class FieldEncryptionPersistenceTests(PostgresFixture fixture)
{
    private const string Account = "IR890000000000000012344567";
    private const string NewAccount = "IR580000000000000098765432";
    private const string SyntheticNationalId = "1234567891";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task All_six_fields_are_authenticated_and_legacy_backfill_is_idempotent()
    {
        Environment.SetEnvironmentVariable("Onboarding__FieldEncryption__AllowLegacyPlaintext", "true");
        await using (var owner = OnboardingDbContext.Create(fixture.Owner))
        {
            await owner.Database.MigrateAsync(Ct);
            owner.Database.HasPendingModelChanges().ShouldBeFalse();
        }

        var now = new DateTimeOffset(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);
        var restaurantUser = Ids.New();
        var restaurant = RestaurantApplication.Submit(restaurantUser,
            new RestaurantRegistration("Test Kitchen", "12 Test Street", 35.7, 51.4, Ids.New(), Sheba.Create(Account).Value, true), now).Value;
        var courier = Courier.RegisterIndependent(Ids.New(),
            new IndependentCourierRegistration("Test Courier", NationalId.Create(SyntheticNationalId).Value,
                "12\u062834567", VehicleType.Car, Sheba.Create(Account).Value), now).Value;
        var fleet = Fleet.Create("Test Fleet", FleetType.Taxi, Ids.New(), now).Value;
        var change = ShebaChangeRequest.Request(restaurantUser, DocumentOwner.Restaurant, Account, NewAccount, false, now).Value;
        change.Reject(Account, Ids.New(), "Synthetic review", now).IsSuccess.ShouldBeTrue();

        await using (var db = OnboardingDbContext.Create(fixture.App))
        {
            db.AddRange(restaurant, courier, fleet, change);
            db.Entry(fleet).Property(x => x.Sheba).CurrentValue = Account;
            await db.SaveChangesAsync(Ct);
        }

        var fields = new[]
        {
            ("couriers", "national_id", courier.Id, SyntheticNationalId, FieldEncryption.NationalIdAad),
            ("couriers", "sheba", courier.Id, Account, FieldEncryption.ShebaAad),
            ("fleets", "sheba", fleet.Id, Account, FieldEncryption.ShebaAad),
            ("restaurant_applications", "sheba", restaurant.Id, Account, FieldEncryption.ShebaAad),
            ("sheba_change_requests", "new_sheba", change.Id, NewAccount, FieldEncryption.ShebaAad),
            ("sheba_change_requests", "previous_sheba", change.Id, Account, FieldEncryption.ShebaAad),
        };
        await using var connection = new NpgsqlConnection(fixture.App);
        await connection.OpenAsync(Ct);
        var crypto = FieldEncryption.FromEnvironment();
        foreach (var (table, column, id, plain, aad) in fields)
        {
            var raw = await ReadAsync(connection, table, column, id);
            raw.StartsWith(FieldEncryption.Prefix, StringComparison.Ordinal).ShouldBeTrue();
            (crypto.Decrypt(raw, aad) == plain).ShouldBeTrue();

            await using var legacy = new NpgsqlCommand($"UPDATE onboarding.{table} SET {column} = @value WHERE id = @id", connection);
            legacy.Parameters.AddWithValue("value", plain);
            legacy.Parameters.AddWithValue("id", id);
            (await legacy.ExecuteNonQueryAsync(Ct)).ShouldBe(1);
        }

        await using (var legacyReader = OnboardingDbContext.Create(fixture.App))
        {
            var stored = await legacyReader.Couriers.AsNoTracking().SingleAsync(x => x.Id == courier.Id, Ct);
            (stored.Sheba == Account && stored.NationalId == SyntheticNationalId).ShouldBeTrue();
        }

        (await FieldEncryptionBackfill.RunAsync(fixture.Owner, crypto, Ct)).ShouldBe(6);
        var converted = new List<string>();
        foreach (var (table, column, id, plain, aad) in fields)
        {
            var raw = await ReadAsync(connection, table, column, id);
            raw.StartsWith(FieldEncryption.Prefix, StringComparison.Ordinal).ShouldBeTrue();
            (crypto.Decrypt(raw, aad) == plain).ShouldBeTrue();
            converted.Add(raw);
        }

        (await FieldEncryptionBackfill.RunAsync(fixture.Owner, crypto, Ct)).ShouldBe(0);
        for (var index = 0; index < fields.Length; index++)
        {
            var (table, column, id, _, _) = fields[index];
            (converted[index] == await ReadAsync(connection, table, column, id)).ShouldBeTrue();
        }

        await using var reopened = OnboardingDbContext.Create(fixture.App);
        var restored = await reopened.ShebaChangeRequests.AsNoTracking().SingleAsync(x => x.Id == change.Id, Ct);
        (restored.NewSheba == NewAccount && restored.PreviousSheba == Account).ShouldBeTrue();
        (ShebaChangeRequest.Mask(restored.NewSheba) == Sheba.Create(NewAccount).Value.Masked).ShouldBeTrue();
    }

    private static async Task<string> ReadAsync(NpgsqlConnection connection, string table, string column, Guid id)
    {
        await using var command = new NpgsqlCommand($"SELECT {column} FROM onboarding.{table} WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        return (string)(await command.ExecuteScalarAsync(Ct))!;
    }
}
