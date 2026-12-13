// TDD skeleton (E7)
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Active;


public sealed record GetActiveOrderQuery : IQuery<Result<ActiveOrderDto?>>;

public sealed class GetActiveOrderQueryHandler : IQueryHandler<GetActiveOrderQuery, Result<ActiveOrderDto?>>
{
    public ValueTask<Result<ActiveOrderDto?>> Handle(GetActiveOrderQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
