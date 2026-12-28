using Dokoon.BuildingBlocks.Infrastructure.Security;
using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Microsoft.VisualBasic.FileIO;

namespace Dokoon.FieldCrypto;

internal static class Program
{
    internal static async Task<int> Main(string[] args)
    {
        try
        {
            if (args is ["backfill"])
            {
                var connection = Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
                    ?? throw new InvalidOperationException();
                var count = await FieldEncryptionBackfill.RunAsync(connection, FieldEncryption.FromEnvironment());
                Console.WriteLine(count);
                return 0;
            }

            if (args.Length is not (2 or 4) || args[0] is not ("encrypt" or "decrypt")
                || args[1] is not ("sheba" or "national-id"))
            {
                Console.Error.WriteLine("Usage: encrypt|decrypt sheba|national-id [--csv-column N] | backfill");
                return 2;
            }

            var crypto = FieldEncryption.FromEnvironment();
            var aad = args[1] == "sheba" ? FieldEncryption.ShebaAad : FieldEncryption.NationalIdAad;
            string Transform(string input) => args[0] == "encrypt" ? crypto.Encrypt(input, aad) : crypto.Decrypt(input, aad);
            if (args.Length == 2)
            {
                while (Console.ReadLine() is { } row)
                {
                    Console.WriteLine(Transform(row));
                }

                return 0;
            }

            if (args[2] != "--csv-column" || !int.TryParse(args[3], out var column) || column < 1)
            {
                Console.Error.WriteLine("Provide a positive, 1-based CSV column index.");
                return 2;
            }

            using var parser = new TextFieldParser(Console.In)
            {
                TextFieldType = FieldType.Delimited,
                HasFieldsEnclosedInQuotes = true,
                TrimWhiteSpace = false,
            };
            parser.SetDelimiters(",");
            while (!parser.EndOfData)
            {
                var fields = parser.ReadFields() ?? throw new InvalidOperationException();
                if (column > fields.Length)
                {
                    throw new InvalidOperationException();
                }

                fields[column - 1] = Transform(fields[column - 1]);
                Console.WriteLine(string.Join(',', fields.Select(EscapeCsv)));
            }

            return 0;
        }
        catch (Exception)
        {
            // Exception text can include input, database connection information or provider values.
            Console.Error.WriteLine("Field crypto operation failed.");
            return 1;
        }
    }

    private static string EscapeCsv(string field) => "\"" + field.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
