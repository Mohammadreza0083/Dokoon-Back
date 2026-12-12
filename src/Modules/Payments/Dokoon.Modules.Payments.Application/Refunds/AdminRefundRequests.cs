// TDD skeleton (E8)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Refunds;

public sealed record ListRefundsQuery(string? Status, string? Cursor) : IQuery<Result<RefundPageDto>>;

public sealed class ListRefundsQueryValidator : AbstractValidator<ListRefundsQuery>
{
}

public sealed class ListRefundsQueryHandler : IQueryHandler<ListRefundsQuery, Result<RefundPageDto>>
{
    public ValueTask<Result<RefundPageDto>> Handle(ListRefundsQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record CompleteRefundCommand(Guid Id, string BankReference) : ICommand<Result<RefundDto>>;

public sealed class CompleteRefundCommandValidator : AbstractValidator<CompleteRefundCommand>
{
}

public sealed class CompleteRefundCommandHandler : ICommandHandler<CompleteRefundCommand, Result<RefundDto>>
{
    public ValueTask<Result<RefundDto>> Handle(CompleteRefundCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record RefundDto(Guid Id, Guid OrderId, long Amount, string Reason, string Status, DateTimeOffset CreatedAt);
public sealed record RefundPageDto(IReadOnlyList<RefundDto> Items, string? NextCursor);
public sealed record CompleteRefundBody(string BankReference);
