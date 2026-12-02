using Dokoon.Modules.Geo.Application.Abstractions;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Geo.Application.CheckZone;

#pragma warning disable CS9113 // red phase: removed with the implementation
public sealed class CheckZoneQueryHandler(IGeoReadStore store) : IQueryHandler<CheckZoneQuery, Result<ZoneCheckDto>>
{
    public ValueTask<Result<ZoneCheckDto>> Handle(CheckZoneQuery query, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
