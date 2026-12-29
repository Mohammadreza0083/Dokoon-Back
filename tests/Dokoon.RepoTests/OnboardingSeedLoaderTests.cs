using System.Text;
using System.Text.Json;

namespace Dokoon.RepoTests;

/// <summary>
/// The onboarding seed is JSON loaded through COPY ... FROM STDIN in text format. COPY treats a
/// backslash as an escape, so the JSON's "\u062c" would arrive as "u062c" and jsonb would reject it.
/// The loader doubles every backslash first; this test pins both the transform and the script line.
/// </summary>
public sealed class OnboardingSeedLoaderTests
{
    private const string Json = "deploy/db/seed/onboarding-dev.json";
    private const string Pipeline = @"tr -d '\r\n' < deploy/db/seed/onboarding-dev.json | sed 's/\\/\\\\/g'";

    [Fact]
    public void The_loader_doubles_backslashes_before_COPY()
        => RepoFiles.Read("scripts/seed-dev.sh").ShouldContain(Pipeline);

    [Fact]
    public void Without_the_transform_the_escapes_are_lost_and_with_it_the_JSON_survives()
    {
        var original = RepoFiles.Read(Json);
        original.ShouldContain("\\u06");

        // COPY text format: \\ is one backslash, \n a newline, any other \x is x.
        CopyUnescape(original).ShouldContain("u06");

        var doubled = original.Replace("\\", "\\\\", StringComparison.Ordinal);
        CopyUnescape(doubled).ShouldBe(original);

        using var parsed = JsonDocument.Parse(CopyUnescape(doubled));
        parsed.RootElement.GetProperty("docTypes")[0].GetProperty("label").GetString()!.Any(c => c > '\u007F').ShouldBeTrue();
    }

    private static string CopyUnescape(string input)
    {
        var output = new StringBuilder(input.Length);
        for (var i = 0; i < input.Length; i++)
        {
            if (input[i] != '\\' || i + 1 == input.Length)
            {
                output.Append(input[i]);
                continue;
            }

            i++;
            output.Append(input[i] switch { 'n' => '\n', 'r' => '\r', 't' => '\t', _ => input[i] });
        }

        return output.ToString();
    }

    [Theory]
    [InlineData("onboarding.fleets")]
    [InlineData("onboarding.couriers")]
    public void Seeded_partners_get_a_city_because_the_admin_lists_hide_rows_without_one(string table)
    {
        var statements = RepoFiles.Read("scripts/seed-dev.sh").Split(';');

        var inserts = statements.Where(sql => sql.Contains($"INSERT INTO {table}", StringComparison.Ordinal)).ToArray();
        inserts.ShouldNotBeEmpty();
        inserts.ShouldAllBe(sql => sql.Contains("city_id", StringComparison.Ordinal)
            && sql.Contains("city_row.id", StringComparison.Ordinal));
        // Databases seeded before this fix are repaired by running the seed again.
        statements.ShouldContain(sql => sql.Contains($"UPDATE {table}", StringComparison.Ordinal)
            && sql.Contains("city_id IS NULL", StringComparison.Ordinal));
    }
}
