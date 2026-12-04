// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Me;

public sealed class GetMeQueryHandler(ICustomerProfileRepository profiles, IUserDirectory users, ICustomerActivity activity)
    : IQueryHandler<GetMeQuery, Result<MeDto>>
{
    public ValueTask<Result<MeDto>> Handle(GetMeQuery query, CancellationToken cancellationToken) => throw new NotImplementedException();
}

public sealed class UpdateMeCommandHandler(
    ICustomerProfileRepository profiles, IUserDirectory users, ICityDirectory cities, ICustomerActivity activity)
    : ICommandHandler<UpdateMeCommand, Result<MeDto>>
{
    public ValueTask<Result<MeDto>> Handle(UpdateMeCommand command, CancellationToken cancellationToken) => throw new NotImplementedException();
}

public sealed class DeleteAccountCommandHandler(ICustomerProfileRepository profiles, TimeProvider clock)
    : ICommandHandler<DeleteAccountCommand, Result>
{
    public ValueTask<Result> Handle(DeleteAccountCommand command, CancellationToken cancellationToken) => throw new NotImplementedException();
}
