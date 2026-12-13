// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Dispatch.Infrastructure;


public sealed class DefaultEarningPolicy : ICourierEarningPolicy
{
    public long EarnFor(OrderDispatchInfo order) => throw new NotImplementedException();
}
