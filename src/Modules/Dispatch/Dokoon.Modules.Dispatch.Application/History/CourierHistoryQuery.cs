// TDD skeleton (E7)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.History;


public sealed record CourierHistoryQuery(string? Cursor) : IQuery<Result<CourierHistoryPage>>;

public sealed class CourierHistoryQueryValidator : AbstractValidator<CourierHistoryQuery> { }

public sealed class CourierHistoryQueryHandler : IQueryHandler<CourierHistoryQuery, Result<CourierHistoryPage>>
{
    public ValueTask<Result<CourierHistoryPage>> Handle(CourierHistoryQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
