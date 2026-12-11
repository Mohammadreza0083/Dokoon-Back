// TDD skeleton (E5)
namespace Dokoon.Modules.Content.Contracts;

public enum PartnerKind { Restaurant, Courier }

public sealed record PartnerDocType(Guid Id, string Key, bool Required, string Stage, IReadOnlyList<string> Accept, int MaxMb);

public interface IPartnerDocTypes
{
    Task<IReadOnlyList<PartnerDocType>> ActiveAsync(PartnerKind kind, CancellationToken ct);
}
