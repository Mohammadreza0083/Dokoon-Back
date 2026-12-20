using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Domain.Promos;

public sealed class PromoReservation : AggregateRoot<Guid>
{
    public const string Reserved = "reserved";
    public const string Consumed = "consumed";
    public const string Released = "released";

    public Guid PromoId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid OrderId { get; private set; }
    public long Discount { get; private set; }
    public string Status { get; private set; } = Reserved;
    public DateTimeOffset CreatedAt { get; private set; }

    public static PromoReservation Create(Guid promoId, Guid userId, Guid orderId, long discount, DateTimeOffset now)
        => new()
        {
            Id = Ids.New(),
            PromoId = promoId,
            UserId = userId,
            OrderId = orderId,
            Discount = discount,
            CreatedAt = now,
        };
}
