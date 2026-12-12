// TDD skeleton (E7)
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Dispatch.Application.Abstractions;


public interface ICourierEarningPolicy
{
    long EarnFor(OrderDispatchInfo order);
}
