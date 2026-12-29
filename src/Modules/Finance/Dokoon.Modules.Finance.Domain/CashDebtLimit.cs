namespace Dokoon.Modules.Finance.Domain;

public static class CashDebtLimit
{
    public const string Ok = "ok";
    public const string Warn = "warn";
    public const string Capped = "capped";

    public static bool BlocksCash(long outstanding, long? cap) => cap is { } limit && outstanding >= limit;

    /// <summary>The smallest debt that shows the warning, or null without a cap.</summary>
    public static long? WarnAt(long? cap, int warnPercent)
        => cap is { } limit ? decimal.ToInt64(decimal.Ceiling((decimal)limit * warnPercent / 100)) : null;

    /// <summary>ok, warn from the given percent of the cap, or capped once cash is blocked.</summary>
    public static string LevelOf(long outstanding, long? cap, int warnPercent)
        => BlocksCash(outstanding, cap) ? Capped
            : cap is { } limit && (decimal)outstanding * 100 >= (decimal)limit * warnPercent ? Warn : Ok;
}
