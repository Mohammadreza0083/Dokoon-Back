namespace Dokoon.Modules.Onboarding.Contracts;

public sealed record CourierStatementBeneficiary(Guid Id, bool IsFleet);

public interface ICourierStatementBeneficiaries
{
    /// <summary>Translate the admin directory courier ID into the user ID recorded on deliveries.</summary>
    Task<Guid?> CourierUserIdAsync(Guid courierId, CancellationToken ct);

    /// <summary>Returns display names only, never verified account-holder details.</summary>
    Task<IReadOnlyDictionary<CourierStatementBeneficiary, string>> DisplayNamesAsync(
        IReadOnlyList<CourierStatementBeneficiary> beneficiaries, CancellationToken ct);
}
