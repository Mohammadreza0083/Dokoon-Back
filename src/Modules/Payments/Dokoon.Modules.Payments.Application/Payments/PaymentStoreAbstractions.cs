using Dokoon.Modules.Payments.Domain.Payments;

namespace Dokoon.Modules.Payments.Application.Payments;

/// <summary>
/// The payment settings the application layer may read; the options type itself lives in the
/// infrastructure layer, so this keeps the dependency direction inward.
/// </summary>
public interface IPaymentSettings
{
    string? CallbackBaseUrl { get; }
    string? ReturnUrl { get; }
    int MaxAttemptsPerOrder { get; }
    int MaxDebtAttempts { get; }
    int DebtAttemptWindowMinutes { get; }
    int DebtPendingTtlMinutes { get; }
    string? DebtReturnUrl(string returnApp);
}

/// <summary>Payment reads and writes the handlers need; the implementation owns the Payments schema.</summary>
public interface IPaymentStore
{
    /// <summary>The attempt of this gateway with that provider reference, or null.</summary>
    Task<Payment?> FindAsync(string kind, string providerRef, CancellationToken ct);

    Task<PaymentStatus?> StatusAsync(Guid paymentId, CancellationToken ct);
    Task<string?> FailureReasonAsync(Guid paymentId, CancellationToken ct);
    Task<int> CountDebtAttemptsAsync(Guid restaurantId, DateTimeOffset since, CancellationToken ct);
    Task<T> ExecuteForRestaurantAsync<T>(Guid restaurantId, Func<CancellationToken, Task<T>> body, CancellationToken ct);

    /// <summary>Every attempt made for the order, successful or not.</summary>
    Task<int> CountAttemptsAsync(Guid orderId, CancellationToken ct);

    void Add(Payment payment);

    Task<T> ExecuteForOrderAsync<T>(Guid orderId, Func<CancellationToken, Task<T>> body, CancellationToken ct);
}

/// <summary>
/// Serializes work on one payment row: the body runs while the row is locked
/// (SELECT ... FOR UPDATE), inside the ambient transaction when a command opened one,
/// otherwise inside a transaction this store begins and commits itself.
/// </summary>
public interface IPaymentSettlementStore
{
    Task ExecuteLockedAsync(Guid paymentId, Func<Payment?, CancellationToken, Task> body, CancellationToken ct);
}
