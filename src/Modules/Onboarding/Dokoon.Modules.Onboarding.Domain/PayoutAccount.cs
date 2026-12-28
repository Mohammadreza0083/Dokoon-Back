using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Onboarding.Domain;

/// <summary>One manual check of an account holder. Rows are only added, never edited.</summary>
public sealed class PayoutAccount
{
    public const int HolderNameMaxLength = 120;
    public const int ReasonMaxLength = 500;

    private PayoutAccount() { }

    public Guid Id { get; private set; }
    public PayoutBeneficiaryKind Kind { get; private set; }
    public Guid BeneficiaryId { get; private set; }

    /// <summary>The full account number. Never logged.</summary>
    public string Sheba { get; private set; } = string.Empty;

    public string HolderName { get; private set; } = string.Empty;
    public Guid VerifiedBy { get; private set; }
    public DateTimeOffset VerifiedAt { get; private set; }
    public string Reason { get; private set; } = string.Empty;

    public static PayoutAccount Verify(PayoutBeneficiary beneficiary, Sheba sheba, string holderName, Guid actorId,
        string reason, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(beneficiary);
        ArgumentNullException.ThrowIfNull(sheba);
        return new PayoutAccount
        {
            Id = Ids.New(),
            Kind = beneficiary.Kind,
            BeneficiaryId = beneficiary.Id,
            Sheba = sheba.Value,
            HolderName = holderName.Trim(),
            VerifiedBy = actorId,
            VerifiedAt = now,
            Reason = reason.Trim().Replace(sheba.Value[2..], "****", StringComparison.Ordinal),
        };
    }
}
