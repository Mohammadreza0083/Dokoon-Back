using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain.Jobs;


public enum OfferStatus { Pending, Accepted, Rejected, Expired, Revoked }

/// <summary>One courier's invitation to take a job; unique per (job, courier).</summary>
public sealed class DeliveryOffer : Entity<Guid>
{
    private DeliveryOffer() { }

    public Guid JobId { get; private set; }
    public Guid CourierUserId { get; private set; }
    public int Wave { get; private set; }
    public OfferStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? WithdrawnAt { get; private set; }
    public DeliveryJob? Job { get; private set; }

    internal static DeliveryOffer Create(Guid jobId, Guid courierUserId, int wave, DateTimeOffset now, TimeSpan ttl)
        => new()
        {
            Id = Ids.New(),
            JobId = jobId,
            CourierUserId = courierUserId,
            Wave = wave,
            Status = OfferStatus.Pending,
            CreatedAt = now,
            ExpiresAt = now + ttl,
        };

    public bool IsLive(DateTimeOffset now) => Status == OfferStatus.Pending && now < ExpiresAt;

    internal void Accept(DateTimeOffset now)
    {
        Status = OfferStatus.Accepted;
        WithdrawnAt = now;
    }

    internal void Reject(DateTimeOffset now)
    {
        Status = OfferStatus.Rejected;
        WithdrawnAt = now;
    }

    internal void Expire(DateTimeOffset now)
    {
        Status = OfferStatus.Expired;
        WithdrawnAt = now;
    }

    /// <summary>The courier gave the accepted job back; history shows it as withdrawn.</summary>
    internal void Withdraw(DateTimeOffset now) => WithdrawnAt = now;

    /// <summary>Withdraws a pending offer without an answer from the courier.</summary>
    public void Revoke(DateTimeOffset now)
    {
        Status = OfferStatus.Revoked;
        WithdrawnAt = now;
    }
}
