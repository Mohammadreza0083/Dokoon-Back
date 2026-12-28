namespace Dokoon.Modules.Onboarding.Application.Admin;

/// <summary>The three digits after the check digits of an Iranian Sheba name the bank.</summary>
public static class IranianBanks
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["010"] = "\u0628\u0627\u0646\u06A9 \u0645\u0631\u06A9\u0632\u06CC",
        ["011"] = "\u0635\u0646\u0639\u062A \u0648 \u0645\u0639\u062F\u0646",
        ["012"] = "\u0645\u0644\u062A",
        ["013"] = "\u0631\u0641\u0627\u0647 \u06A9\u0627\u0631\u06AF\u0631\u0627\u0646",
        ["014"] = "\u0645\u0633\u06A9\u0646",
        ["015"] = "\u0633\u067E\u0647",
        ["016"] = "\u06A9\u0634\u0627\u0648\u0631\u0632\u06CC",
        ["017"] = "\u0645\u0644\u06CC",
        ["018"] = "\u062A\u062C\u0627\u0631\u062A",
        ["019"] = "\u0635\u0627\u062F\u0631\u0627\u062A",
        ["020"] = "\u062A\u0648\u0633\u0639\u0647 \u0635\u0627\u062F\u0631\u0627\u062A",
        ["021"] = "\u067E\u0633\u062A \u0628\u0627\u0646\u06A9",
        ["022"] = "\u062A\u0648\u0633\u0639\u0647 \u062A\u0639\u0627\u0648\u0646",
        ["053"] = "\u06A9\u0627\u0631\u0622\u0641\u0631\u06CC\u0646",
        ["054"] = "\u067E\u0627\u0631\u0633\u06CC\u0627\u0646",
        ["055"] = "\u0627\u0642\u062A\u0635\u0627\u062F \u0646\u0648\u06CC\u0646",
        ["056"] = "\u0633\u0627\u0645\u0627\u0646",
        ["057"] = "\u067E\u0627\u0633\u0627\u0631\u06AF\u0627\u062F",
        ["058"] = "\u0633\u0631\u0645\u0627\u06CC\u0647",
        ["059"] = "\u0633\u06CC\u0646\u0627",
        ["060"] = "\u0642\u0631\u0636\u200C\u0627\u0644\u062D\u0633\u0646\u0647 \u0645\u0647\u0631 \u0627\u06CC\u0631\u0627\u0646",
        ["061"] = "\u0634\u0647\u0631",
        ["062"] = "\u0622\u06CC\u0646\u062F\u0647",
        ["064"] = "\u06AF\u0631\u062F\u0634\u06AF\u0631\u06CC",
        ["066"] = "\u062F\u06CC",
        ["069"] = "\u0627\u06CC\u0631\u0627\u0646 \u0632\u0645\u06CC\u0646",
        ["070"] = "\u0642\u0631\u0636\u200C\u0627\u0644\u062D\u0633\u0646\u0647 \u0631\u0633\u0627\u0644\u062A",
        ["078"] = "\u062E\u0627\u0648\u0631\u0645\u06CC\u0627\u0646\u0647",
    };

    /// <returns>The Persian bank name, or an empty string for a code that is not in the table.</returns>
    public static string NameOf(string sheba)
        => sheba is { Length: 26 } && Names.TryGetValue(sheba[4..7], out var name) ? name : string.Empty;
}
