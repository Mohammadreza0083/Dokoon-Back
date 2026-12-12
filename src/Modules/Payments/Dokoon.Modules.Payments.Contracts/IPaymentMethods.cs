// TDD skeleton (E8)
namespace Dokoon.Modules.Payments.Contracts;

public interface IPaymentMethods
{
    Task<bool> OnlineAvailableAsync(CancellationToken ct);
}
