namespace Dokoon.Modules.Identity.Contracts;

public interface IAdminCustomerDirectory
{
    Task<Guid?> FindByMobileAsync(string mobile, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, string>> GetMaskedMobilesAsync(IReadOnlyList<Guid> ids, CancellationToken ct);
}
