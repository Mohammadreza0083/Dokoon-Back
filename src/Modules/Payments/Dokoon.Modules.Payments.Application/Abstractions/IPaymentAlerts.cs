// TDD skeleton (E8)
namespace Dokoon.Modules.Payments.Application.Abstractions;

public interface IPaymentAlerts
{
    void Raise(string code, Guid subjectId);
}
