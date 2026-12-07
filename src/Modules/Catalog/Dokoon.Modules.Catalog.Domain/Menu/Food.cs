// TDD skeleton (E4): signatures only; FoodTests, FoodDiscountTests and FoodPhotoTests define the behavior.
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Domain.Menu;

public enum PhotoStatus
{
    None,
    Pending,
    Approved,
    Rejected,
}

/// <summary>The plain fields of FoodInput.</summary>
public sealed record FoodDetails(string Name, string? Description, long Price, Guid CategoryId, string? Art, bool Available);

/// <summary>A food of one restaurant (B-24). Soft-deleted: orders keep their own snapshot.</summary>
public sealed class Food : AggregateRoot<Guid>
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 80;
    public const int DescriptionMaxLength = 300;
    public const long MaxPrice = 100_000_000;
    public const int MaxPerRestaurant = 500;
    public const int MaxGroups = 10;
    public const int RejectReasonMaxLength = 200;

    private Food() { }

    public Guid RestaurantId { get; private set; }
    public Guid CategoryId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary><see cref="Text.PersianText.Normalize"/> of the name, for search.</summary>
    public string SearchText { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Base price in toman, before any discount.</summary>
    public long Price { get; private set; }

    public string? Art { get; private set; }
    public bool Available { get; private set; }
    public IReadOnlyList<OptionGroup> Groups => throw new NotImplementedException();

    /// <summary>As stored; may have expired. Use <see cref="DiscountAt"/> for what counts now.</summary>
    public FoodDiscount? Discount { get; private set; }

    public PhotoStatus PhotoStatus { get; private set; }

    /// <summary>The upload waiting for review.</summary>
    public Guid? PendingPhotoUploadId { get; private set; }

    public string? PhotoRejectReason { get; private set; }

    /// <summary>Public URL of the last approved photo; stays while a newer one waits for review.</summary>
    public string? PhotoUrl { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    public bool IsDeleted => DeletedAt is not null;

    /// <summary>
    /// <c>NAME_INVALID</c>, <c>PRICE_INVALID</c> (1..100,000,000), <c>OPTION_GROUP_INVALID</c> (more than 10
    /// groups or a bad group), <c>DISCOUNT_INVALID</c>. <paramref name="groups"/> null = no groups.
    /// </summary>
    public static Result<Food> Create(
        Guid restaurantId, FoodDetails details, IReadOnlyList<OptionGroupInput>? groups, DiscountInput? discount, DateTimeOffset now)
        => throw new NotImplementedException();

    /// <summary>
    /// PUT: replaces the fields and the discount (null removes it). <paramref name="groups"/> null keeps the
    /// current groups (allowExtras off: the contract says groups are ignored). A new price that is not above
    /// the kept discount price is <c>DISCOUNT_INVALID</c>.
    /// </summary>
    public Result Update(FoodDetails details, IReadOnlyList<OptionGroupInput>? groups, DiscountInput? discount, DateTimeOffset now)
        => throw new NotImplementedException();

    public void SetAvailable(bool available, DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>PATCH {discount: null}: ends the discount now. Idempotent.</summary>
    public void EndDiscount(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>The discount that counts at <paramref name="now"/>, or null.</summary>
    public FoodDiscount? DiscountAt(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>What the customer pays for the food itself: the active discount price, else the base price.</summary>
    public long CustomerPriceAt(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>The job of B-25: drops an expired discount. True when something changed.</summary>
    public bool ClearExpiredDiscount(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>Soft delete; idempotent.</summary>
    public void Delete(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>B-26: a new photo waits for review (replaces a pending one; keeps the approved URL).</summary>
    public void SubmitPhoto(Guid uploadId, DateTimeOffset now) => throw new NotImplementedException();

    /// <returns><c>PHOTO_NOT_PENDING</c> when nothing waits for review.</returns>
    public Result ApprovePhoto(string publicUrl, DateTimeOffset now) => throw new NotImplementedException();

    /// <returns><c>PHOTO_NOT_PENDING</c> when nothing waits for review; the reason is trimmed, 1..200.</returns>
    public Result RejectPhoto(string reason, DateTimeOffset now) => throw new NotImplementedException();
}
