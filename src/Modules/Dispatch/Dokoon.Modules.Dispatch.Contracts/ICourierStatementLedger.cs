using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Contracts;

public sealed record CourierStatementFreeze(Guid BeneficiaryId, bool IsFleet, Guid CityId, DateOnly PeriodStart,
    Guid ActorUserId, DateTimeOffset Now, string Reason, Guid? PayoutAccountId = null)
{
    public override string ToString() => nameof(CourierStatementFreeze);
}

public sealed record CourierStatementSnapshot(Guid Id, Guid BeneficiaryId, bool IsFleet, Guid CityId,
    DateOnly PeriodStart, DateOnly PeriodEnd, long Earnings, long CashCollected, long Amount, int DeliveryCount,
    DateTimeOffset FrozenAt, DateTimeOffset? PaidAt, Guid? FirstApprovedBy = null, DateTimeOffset? FirstApprovedAt = null,
    Guid? PayoutAccountId = null);

public sealed record CourierStatementPage(int Total, IReadOnlyList<CourierStatementSnapshot> Items);

/// <summary>Records and reads frozen courier and fleet statements. Payment confirmation records an external action.</summary>
public interface ICourierStatementLedger
{
    Task<Result<CourierStatementSnapshot>> FreezeAsync(CourierStatementFreeze request, CancellationToken ct);
    Task<CourierStatementPage> ListAsync(Guid? scopeCityId, string? status, string? search, int page, int pageSize,
        CancellationToken ct);
    Task<CourierStatementSnapshot?> FindAsync(Guid statementId, Guid? scopeCityId, CancellationToken ct);
    Task<Result<CourierStatementSnapshot>> ConfirmPaidAsync(Guid statementId, Guid? scopeCityId, Guid actorUserId,
        DateTimeOffset now, string reason, CancellationToken ct, long threshold = PayoutApproval.DefaultThreshold,
        Guid? validFirstApprover = null, Guid? payoutAccountId = null);
}
