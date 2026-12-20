namespace Dokoon.Modules.Identity.Contracts;

public interface ITransactionalSms
{
    Task SendAsync(string phone, string templateId, IReadOnlyList<string> tokens, CancellationToken ct);
}
