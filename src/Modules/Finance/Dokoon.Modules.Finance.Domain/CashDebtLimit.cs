namespace Dokoon.Modules.Finance.Domain;

public static class CashDebtLimit
{
    public static bool BlocksCash(long outstanding, long? cap) => cap is { } limit && outstanding >= limit;
}
