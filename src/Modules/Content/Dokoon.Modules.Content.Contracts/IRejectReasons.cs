namespace Dokoon.Modules.Content.Contracts;

/// <summary>Reads the admin's rejection reasons for the restaurant panel.</summary>
public interface IRejectReasons
{
    /// <returns>Every reason in the admin's order; never empty, so a restaurant can always answer an order.</returns>
    Task<IReadOnlyList<RejectReasonInfo>> ListAsync(CancellationToken ct);
}

/// <param name="Id">The admin's own identifier, for example <c>busy</c>.</param>
/// <param name="Label">Text shown to the restaurant and the customer.</param>
/// <param name="Fault">RESTAURANT, LOGHMECHI, CUSTOMER or NONE.</param>
/// <param name="AppliesTo">DELIVERY and/or PICKUP.</param>
public sealed record RejectReasonInfo(string Id, string Label, string Fault, IReadOnlyList<string> AppliesTo)
{
    /// <summary>Whether an order of this fulfillment type can be rejected with the reason.</summary>
    public bool Applies(string fulfillment) => AppliesTo.Contains(fulfillment, StringComparer.OrdinalIgnoreCase);
}
