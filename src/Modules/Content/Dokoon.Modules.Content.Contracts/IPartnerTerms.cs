namespace Dokoon.Modules.Content.Contracts;

public interface IPartnerTerms
{
    public const int MaxVersionLength = 32;
    public const int MaxBodyLength = 20_000;

    Task<string?> GetCurrentVersionAsync(CancellationToken ct);
}
