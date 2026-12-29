using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Payments.Domain.Payments;

public enum PaymentStatus { Initiated, Succeeded, Failed, Expired }

/// <summary>
/// One attempt to pay an order through one gateway. Amounts are toman here and rial on the wire
/// (toman x 10). Success is only accepted from a server-side verification whose amount matches.
/// </summary>
public sealed class Payment : AggregateRoot<Guid>
{
    private Payment()
    {
    }

    public Guid? OrderId { get; private set; }
    public Guid? RestaurantId { get; private set; }
    public string Purpose { get; private set; } = "order";
    public string? ReturnApp { get; private set; }
    public Guid CustomerUserId { get; private set; }
    public long AmountToman { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public string? ProviderRef { get; private set; }
    public string? RefNumber { get; private set; }
    public string? CardMask { get; private set; }
    public string? FailureReason { get; private set; }
    public PaymentStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? SettledAt { get; private set; }

    public static Payment Initiate(Guid orderId, Guid customerUserId, long amountToman, string kind,
        DateTimeOffset expiresAt, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amountToman);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(amountToman, long.MaxValue / 10);
        if (!GatewayKinds.All.Contains(kind, StringComparer.Ordinal))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown gateway kind.");
        }

        return new Payment
        {
            Id = Ids.New(),
            OrderId = orderId,
            CustomerUserId = customerUserId,
            AmountToman = amountToman,
            Kind = kind,
            Status = PaymentStatus.Initiated,
            CreatedAt = now,
            ExpiresAt = expiresAt,
        };
    }

    public static Payment InitiateDebt(Guid restaurantId, Guid managerUserId, long amountToman, string kind,
        string returnApp, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(restaurantId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(managerUserId, Guid.Empty);
        if (returnApp is not ("restaurant-web" or "restaurant-android"))
        {
            throw new ArgumentOutOfRangeException(nameof(returnApp));
        }

        var payment = Initiate(Guid.Empty, managerUserId, amountToman, kind, expiresAt, now);
        payment.OrderId = null;
        payment.RestaurantId = restaurantId;
        payment.Purpose = "restaurant_debt";
        payment.ReturnApp = returnApp;
        return payment;
    }

    /// <summary>The gateway's reference for this attempt; unique per kind.</summary>
    public void Attach(string providerRef)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerRef);
        ProviderRef = providerRef;
    }

    /// <summary>
    /// Only a paid verification of the exact expected rial amount succeeds. A second success is a
    /// no-op that keeps the first reference and raises nothing.
    /// </summary>
    public Result Succeed(GatewayVerification verification, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(verification);
        if (Status == PaymentStatus.Succeeded)
        {
            return Result.Success();
        }

        if (Status != PaymentStatus.Initiated)
        {
            return CommonErrors.Conflict;
        }

        if (!verification.Paid || verification.AmountRial != AmountToman * 10)
        {
            Fail(verification.Paid ? "amount_mismatch" : "not_paid", now);
            return CommonErrors.Conflict;
        }

        Status = PaymentStatus.Succeeded;
        RefNumber = verification.RefNumber;
        CardMask = verification.CardMask;
        SettledAt = now;
        if (RestaurantId is { } restaurantId)
        {
            Raise(new RestaurantDebtPaid(Ids.New(), now, Id, restaurantId, AmountToman, Kind));
        }
        else if (OrderId is { } orderId)
        {
            Raise(new PaymentSucceeded(Ids.New(), now, Id, orderId, AmountToman, Kind));
        }
        return Result.Success();
    }

    /// <summary>A failed attempt; the order stays payable until its deadline.</summary>
    public void Fail(string reason, DateTimeOffset now)
    {
        if (Status != PaymentStatus.Initiated)
        {
            return;
        }

        Status = PaymentStatus.Failed;
        FailureReason = reason;
        SettledAt = now;
        if (OrderId is { } orderId)
        {
            Raise(new PaymentFailed(Ids.New(), now, Id, orderId, reason));
        }
    }

    public void Expire(DateTimeOffset now)
    {
        if (Status != PaymentStatus.Initiated)
        {
            return;
        }

        Status = PaymentStatus.Expired;
        SettledAt = now;
    }
}
