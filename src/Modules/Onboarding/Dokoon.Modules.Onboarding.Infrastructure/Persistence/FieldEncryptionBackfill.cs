using Dokoon.BuildingBlocks.Infrastructure.Security;
using Npgsql;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

/// <summary>Operator-run, restartable migration of legacy sensitive columns. All identifiers are constants.</summary>
public static class FieldEncryptionBackfill
{
    private static readonly (string Table, string Column, string Aad)[] Fields =
    [
        ("couriers", "national_id", FieldEncryption.NationalIdAad),
        ("couriers", "sheba", FieldEncryption.ShebaAad),
        ("fleets", "sheba", FieldEncryption.ShebaAad),
        ("restaurant_applications", "sheba", FieldEncryption.ShebaAad),
        ("sheba_change_requests", "new_sheba", FieldEncryption.ShebaAad),
        ("sheba_change_requests", "previous_sheba", FieldEncryption.ShebaAad),
    ];

    public static async Task<int> RunAsync(string connectionString, FieldEncryption encryption, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(encryption);
        var converted = 0;
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        foreach (var (table, column, aad) in Fields)
        {
            while (true)
            {
                await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
                var rows = new List<(Guid Id, string Ciphertext)>();
                await using (var select = new NpgsqlCommand(
                    $"SELECT id, {column} FROM onboarding.{table} WHERE {column} IS NOT NULL AND {column} NOT LIKE 'v1.%' ORDER BY id LIMIT 200 FOR UPDATE",
                    connection, transaction))
                await using (var reader = await select.ExecuteReaderAsync(cancellationToken))
                {
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        rows.Add((reader.GetGuid(0), encryption.EncryptLegacy(reader.GetString(1), aad)));
                    }
                }

                foreach (var row in rows)
                {
                    await using var update = new NpgsqlCommand(
                        $"UPDATE onboarding.{table} SET {column} = @ciphertext WHERE id = @id",
                        connection, transaction);
                    update.Parameters.AddWithValue("ciphertext", row.Ciphertext);
                    update.Parameters.AddWithValue("id", row.Id);
                    await update.ExecuteNonQueryAsync(cancellationToken);
                }

                await transaction.CommitAsync(cancellationToken);
                converted += rows.Count;
                if (rows.Count == 0)
                {
                    break;
                }
            }
        }

        return converted;
    }
}
