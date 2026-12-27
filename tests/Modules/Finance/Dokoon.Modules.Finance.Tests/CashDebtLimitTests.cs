using Dokoon.Modules.Finance.Domain;

namespace Dokoon.Modules.Finance.Tests;

public sealed class CashDebtLimitTests
{
    [Theory]
    [InlineData(99L, 100L, false)]
    [InlineData(100L, 100L, true)]
    [InlineData(101L, 100L, true)]
    [InlineData(0L, 0L, true)]
    [InlineData(100L, null, false)]
    public void Cap_blocks_cash_at_or_above_the_configured_amount(long outstanding, long? cap, bool blocked)
        => CashDebtLimit.BlocksCash(outstanding, cap).ShouldBe(blocked);
}
