// TDD skeleton (E6)
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Ordering.Infrastructure;

public sealed class RouteEstimator : IRouteEstimator
{
    public int EstimateMinutes(GeoPoint from, GeoPoint to) => throw new NotImplementedException();
}
