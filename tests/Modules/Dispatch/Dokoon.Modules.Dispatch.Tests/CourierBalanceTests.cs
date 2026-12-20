using Dokoon.Modules.Dispatch.Domain.Finance;

namespace Dokoon.Modules.Dispatch.Tests.Finance;

public sealed class CourierBalanceTests
{
    [Theory]
    [InlineData(84_000, 55_000, 29_000)]
    [InlineData(30_000, 55_000, -25_000)]
    public void Actual_cash_reduces_balance_and_debt_is_preserved(long earn, long cash, long expected)
    {
        CourierBalance.Calculate(earn, cash).ShouldBe(expected);
    }
}
