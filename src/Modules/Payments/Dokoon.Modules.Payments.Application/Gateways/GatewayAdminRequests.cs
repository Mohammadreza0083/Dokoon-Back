// TDD skeleton (E8)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Gateways;

public sealed record ListGatewaysQuery() : IQuery<Result<IReadOnlyList<GatewayDto>>>;

public sealed class ListGatewaysQueryValidator : AbstractValidator<ListGatewaysQuery>
{
}

public sealed class ListGatewaysQueryHandler : IQueryHandler<ListGatewaysQuery, Result<IReadOnlyList<GatewayDto>>>
{
    public ValueTask<Result<IReadOnlyList<GatewayDto>>> Handle(ListGatewaysQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record AddGatewayCommand(string Kind, int Priority) : ICommand<Result<GatewayDto>>;

public sealed class AddGatewayCommandValidator : AbstractValidator<AddGatewayCommand>
{
}

public sealed class AddGatewayCommandHandler : ICommandHandler<AddGatewayCommand, Result<GatewayDto>>
{
    public ValueTask<Result<GatewayDto>> Handle(AddGatewayCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record UpdateGatewayCommand(Guid Id, bool? Enabled, int? Priority) : ICommand<Result<GatewayDto>>;

public sealed class UpdateGatewayCommandValidator : AbstractValidator<UpdateGatewayCommand>
{
}

public sealed class UpdateGatewayCommandHandler : ICommandHandler<UpdateGatewayCommand, Result<GatewayDto>>
{
    public ValueTask<Result<GatewayDto>> Handle(UpdateGatewayCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed record DeleteGatewayCommand(Guid Id) : ICommand<Result<Unit>>;

public sealed class DeleteGatewayCommandValidator : AbstractValidator<DeleteGatewayCommand>
{
}

public sealed class DeleteGatewayCommandHandler : ICommandHandler<DeleteGatewayCommand, Result<Unit>>
{
    public ValueTask<Result<Unit>> Handle(DeleteGatewayCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
