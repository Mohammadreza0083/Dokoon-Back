namespace Dokoon.Modules.Onboarding.Contracts;

public enum PayoutBeneficiaryKind { Restaurant, Courier, Fleet }

/// <summary>Who a statement pays: a restaurant ID, an independent courier's user ID, or a fleet ID.</summary>
public sealed record PayoutBeneficiary(PayoutBeneficiaryKind Kind, Guid Id);

/// <summary>What a list may show about a verified account.</summary>
public sealed record PayoutAccountSummary(string HolderName, string Bank, string ShebaMasked);

/// <summary>The full account. Only the audited copy action may read it.</summary>
public sealed record PayoutAccountDetails(string HolderName, string Sheba)
{
    public override string ToString() => nameof(PayoutAccountDetails);
}

/// <summary>
/// Bank accounts whose holder an admin checked by hand. A verified account never changes: a statement keeps
/// its ID, so a later account change does not move money that was already frozen.
/// </summary>
public interface IPayoutAccounts
{
    /// <returns>The verified account that is still the partner's own, or null when it was never checked or has changed since.</returns>
    Task<Guid?> CurrentAsync(PayoutBeneficiary beneficiary, CancellationToken ct);

    Task<IReadOnlyDictionary<Guid, PayoutAccountSummary>> SummariesAsync(IReadOnlyCollection<Guid> accountIds, CancellationToken ct);

    Task<PayoutAccountDetails?> FindAsync(Guid accountId, CancellationToken ct);
}
