using System.Text.Json.Serialization;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Me;

/// <summary>The contract's <c>User</c>. Null name/city are left out of the JSON.</summary>
public sealed record MeDto(
    Guid Id,
    string Phone,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CityId,
    int UnreadNotifications,
    int ActiveOrders);

/// <summary>GET /me. The phone comes from Identity (<c>IUserDirectory</c>); the profile is created on first use.</summary>
public sealed record GetMeQuery(Guid UserId) : IQuery<Result<MeDto>>;

/// <summary>PATCH /me. A null field is left unchanged.</summary>
public sealed record UpdateMeCommand(Guid UserId, string? Name, string? ReferralCode, Guid? CityId) : ICommand<Result<MeDto>>;

/// <summary>DELETE /me: soft delete now, every session ends, anonymized after 30 days. Idempotent (204).</summary>
public sealed record DeleteAccountCommand(Guid UserId) : ICommand<Result>;
