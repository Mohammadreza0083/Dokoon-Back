using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Addresses;

public sealed record LatLngDto(double Lat, double Lng);

/// <summary>The contract's <c>AddressInput</c>. Strings stay as sent; the validator and the domain normalize them.</summary>
public sealed record AddressInput(
    string? Title, string? FullText, string? Plaque, string? Unit, LatLngDto? Location, string? RecipientName, string? RecipientPhone);

/// <summary>The contract's <c>Address</c>: the input plus id and <c>inZone</c>, computed when read.</summary>
public sealed record AddressDto(
    Guid Id,
    string Title,
    string FullText,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Plaque,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Unit,
    LatLngDto Location,
    string RecipientName,
    string RecipientPhone,
    bool InZone);

/// <summary>GET /addresses?cursor=&amp;limit= (owner decision 3: paged, newest first).</summary>
public sealed record ListAddressesQuery(Guid UserId, PageRequest Page) : IQuery<Result<CursorPage<AddressDto>>>;

/// <summary>POST /addresses: 422 OUT_OF_ZONE outside every active zone, 422 ADDRESS_LIMIT_REACHED at 20.</summary>
public sealed record CreateAddressCommand(Guid UserId, AddressInput Input) : ICommand<Result<AddressDto>>;

/// <summary>PATCH /addresses/{id}: same zone check; another customer's address is 404.</summary>
public sealed record UpdateAddressCommand(Guid UserId, Guid AddressId, AddressInput Input) : ICommand<Result<AddressDto>>;

/// <summary>DELETE /addresses/{id}: soft delete, 204; another customer's address is 404.</summary>
public sealed record DeleteAddressCommand(Guid UserId, Guid AddressId) : ICommand<Result>;
