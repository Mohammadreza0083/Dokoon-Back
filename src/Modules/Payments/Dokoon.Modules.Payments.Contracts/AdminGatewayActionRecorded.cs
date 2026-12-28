using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Contracts;

/// <summary>An admin gateway action was committed; carries identifiers only, for the admin activity log.</summary>
public sealed record AdminGatewayActionRecorded(Guid EventId, DateTimeOffset OccurredAt, Guid ActorUserId, string Action,
    Guid GatewayId) : IDomainEvent;
