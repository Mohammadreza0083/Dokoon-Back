using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Domain;
using Dokoon.Modules.Customers.Domain.Addresses;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Addresses;

public sealed class ListAddressesQueryHandler(IAddressRepository addresses, IServiceAreaQuery zones)
    : IQueryHandler<ListAddressesQuery, Result<CursorPage<AddressDto>>>
{
    public async ValueTask<Result<CursorPage<AddressDto>>> Handle(ListAddressesQuery query, CancellationToken cancellationToken)
    {
        if (query.Page.Cursor is { } cursor && !CursorCodec.TryDecode(cursor, out _))
        {
            return CommonErrors.BadRequest;
        }

        var rows = await addresses.ListAsync(new OwnedAddressesSpec(query.UserId, query.Page), cancellationToken);
        var page = CursorPaging.ToPage(rows, query.Page.Limit, row => new CursorPosition(row.CreatedAt, row.Id), row => row);
        var items = new List<AddressDto>(page.Items.Count);
        foreach (var address in page.Items)
        {
            var city = await zones.CityAtAsync(address.Location, cancellationToken);
            items.Add(AddressMapping.ToDto(address, city is not null));
        }

        return new CursorPage<AddressDto>(items, page.NextCursor);
    }
}

/// <summary>Locks the owner first so two parallel creates at the 20th address cannot both pass the count.</summary>
public sealed class CreateAddressCommandHandler(IAddressRepository addresses, IServiceAreaQuery zones, TimeProvider clock)
    : ICommandHandler<CreateAddressCommand, Result<AddressDto>>
{
    public async ValueTask<Result<AddressDto>> Handle(CreateAddressCommand command, CancellationToken cancellationToken)
    {
        var details = AddressMapping.ToDetails(command.Input);
        if (details.IsFailure)
        {
            return details.Error;
        }

        var city = await zones.CityAtAsync(details.Value.Location, cancellationToken);
        if (city is null)
        {
            return CustomerErrors.OutOfZone;
        }

        await addresses.LockOwnerAsync(command.UserId, cancellationToken);
        if (await addresses.CountLiveAsync(command.UserId, cancellationToken) >= Address.MaxPerCustomer)
        {
            return CustomerErrors.AddressLimitReached;
        }

        var address = Address.Create(command.UserId, details.Value, city.Value, clock.GetUtcNow());
        addresses.Add(address);
        return AddressMapping.ToDto(address, inZone: true);
    }
}

public sealed class UpdateAddressCommandHandler(IAddressRepository addresses, IServiceAreaQuery zones, TimeProvider clock)
    : ICommandHandler<UpdateAddressCommand, Result<AddressDto>>
{
    public async ValueTask<Result<AddressDto>> Handle(UpdateAddressCommand command, CancellationToken cancellationToken)
    {
        await addresses.LockOwnerAsync(command.UserId, cancellationToken);
        var address = (await addresses.ListAsync(new OwnedAddressSpec(command.UserId, command.AddressId), cancellationToken)).SingleOrDefault();
        if (address is null)
        {
            return CommonErrors.NotFound;
        }

        var details = AddressMapping.ToDetails(command.Input);
        if (details.IsFailure)
        {
            return details.Error;
        }

        var city = await zones.CityAtAsync(details.Value.Location, cancellationToken);
        if (city is null)
        {
            return CustomerErrors.OutOfZone;
        }

        address.Update(details.Value, city.Value, clock.GetUtcNow());
        return AddressMapping.ToDto(address, inZone: true);
    }
}

public sealed class DeleteAddressCommandHandler(IAddressRepository addresses, TimeProvider clock)
    : ICommandHandler<DeleteAddressCommand, Result>
{
    public async ValueTask<Result> Handle(DeleteAddressCommand command, CancellationToken cancellationToken)
    {
        await addresses.LockOwnerAsync(command.UserId, cancellationToken);
        var address = (await addresses.ListAsync(new OwnedAddressSpec(command.UserId, command.AddressId), cancellationToken)).SingleOrDefault();
        if (address is null)
        {
            return CommonErrors.NotFound;
        }

        address.Delete(clock.GetUtcNow());
        return Result.Success();
    }
}

internal static class AddressMapping
{
    public static Result<AddressDetails> ToDetails(AddressInput input)
    {
        if (input.Location is null || input.Title is null || input.FullText is null || input.RecipientName is null)
        {
            return CommonErrors.BadRequest;
        }

        var location = GeoPoint.Create(input.Location.Lat, input.Location.Lng);
        if (location.IsFailure)
        {
            return location.Error;
        }

        var phone = PhoneNumber.Create(input.RecipientPhone);
        return phone.IsFailure
            ? phone.Error
            : new AddressDetails(input.Title, input.FullText, input.Plaque, input.Unit, location.Value, input.RecipientName, phone.Value);
    }

    public static AddressDto ToDto(Address address, bool inZone)
        => new(address.Id, address.Title, address.FullText, address.Plaque, address.Unit,
            new LatLngDto(address.Lat, address.Lng), address.RecipientName, address.RecipientPhone, inZone);
}
