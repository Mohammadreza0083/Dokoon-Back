// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Addresses;

public sealed class ListAddressesQueryHandler(IAddressRepository addresses, IServiceAreaQuery zones)
    : IQueryHandler<ListAddressesQuery, Result<CursorPage<AddressDto>>>
{
    public ValueTask<Result<CursorPage<AddressDto>>> Handle(ListAddressesQuery query, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

/// <summary>Locks the owner first so two parallel creates at the 20th address cannot both pass the count.</summary>
public sealed class CreateAddressCommandHandler(IAddressRepository addresses, IServiceAreaQuery zones, TimeProvider clock)
    : ICommandHandler<CreateAddressCommand, Result<AddressDto>>
{
    public ValueTask<Result<AddressDto>> Handle(CreateAddressCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed class UpdateAddressCommandHandler(IAddressRepository addresses, IServiceAreaQuery zones, TimeProvider clock)
    : ICommandHandler<UpdateAddressCommand, Result<AddressDto>>
{
    public ValueTask<Result<AddressDto>> Handle(UpdateAddressCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed class DeleteAddressCommandHandler(IAddressRepository addresses, TimeProvider clock)
    : ICommandHandler<DeleteAddressCommand, Result>
{
    public ValueTask<Result> Handle(DeleteAddressCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
