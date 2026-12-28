namespace Dokoon.Modules.Finance.Domain;

public static class CashDebtLimit
{
    public const string Ok = "ok";
    public const string Warn = "warn";
    public const string Capped = "capped";

    public static bool BlocksCash(long outstanding, long? cap) => cap is { } limit && outstanding >= limit;

    /// <summary>ok, warn from the given percent of the cap, or capped once cash is blocked.</summary>
    public static string LevelOf(long outstanding, long? cap, int warnPercent)
        => BlocksCash(outstanding, cap) ? Capped
            : cap is { } limit && (decimal)outstanding * 100 >= (decimal)limit * warnPercent ? Warn : Ok;
}
