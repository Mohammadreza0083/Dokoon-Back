using Dokoon.SharedKernel;
using Dokoon.SharedKernel.Text;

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

    private OptionGroup[] _groups = [];

    private Food() { }

    public Guid RestaurantId { get; private set; }
    public Guid CategoryId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary><see cref="PersianText.Normalize"/> of the name, for search.</summary>
    public string SearchText { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    /// <summary>Base price in toman, before any discount.</summary>
    public long Price { get; private set; }

    public string? Art { get; private set; }
    public bool Available { get; private set; }
    public double Rating { get; private set; }
    public int ReviewCount { get; private set; }
    public long FoodRatingRevision { get; private set; }

    public void SetRating(double rating, int count)
    {
        if (!double.IsFinite(rating) || rating is < 0 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(rating));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(count);
        (Rating, ReviewCount) = (rating, count);
    }

    public IReadOnlyList<OptionGroup> Groups => Array.AsReadOnly(_groups);

    /// <summary>As stored; may have expired. Use <see cref="DiscountAt"/> for what counts now.</summary>
    public FoodDiscount? Discount { get; private set; }

    public PhotoStatus PhotoStatus { get; private set; }

    /// <summary>The upload waiting for review.</summary>
    public Guid? PendingPhotoUploadId { get; private set; }

    public Guid? ReviewedPhotoUploadId { get; private set; }
    public DateTimeOffset? PhotoSubmittedAt { get; private set; }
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
    {
        var food = new Food { Id = Ids.New(), RestaurantId = restaurantId, CreatedAt = now };
        var updated = food.Update(details, groups, discount, now);
        return updated.IsSuccess ? food : updated.Error;
    }

    /// <summary>
    /// PUT: replaces the fields and the discount (null removes it). <paramref name="groups"/> null keeps the
    /// current groups (allowExtras off: the contract says groups are ignored). A new price that is not above
    /// the kept discount price is <c>DISCOUNT_INVALID</c>.
    /// </summary>
    public Result Update(FoodDetails details, IReadOnlyList<OptionGroupInput>? groups, DiscountInput? discount, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        var name = details.Name?.Trim();
        if (name is not { Length: >= NameMinLength and <= NameMaxLength })
        {
            return CatalogErrors.NameInvalid;
        }

        var description = details.Description?.Trim();
        if (description?.Length > DescriptionMaxLength)
        {
            return CommonErrors.BadRequest;
        }

        if (details.Price is < 1 or > MaxPrice)
        {
            return CatalogErrors.PriceInvalid;
        }

        FoodDiscount? replacementDiscount = null;
        if (discount is not null)
        {
            var result = FoodDiscount.Create(details.Price, discount, now);
            if (result.IsFailure)
            {
                return result.Error;
            }

            replacementDiscount = result.Value;
        }

        if (groups is not null)
        {
            var mapped = BuildGroups(groups);
            if (mapped.IsFailure)
            {
                return mapped.Error;
            }

            _groups = mapped.Value;
        }

        Name = name;
        SearchText = PersianText.Normalize(name);
        Description = string.IsNullOrEmpty(description) ? null : description;
        (Price, CategoryId, Art, Available, Discount, UpdatedAt) =
            (details.Price, details.CategoryId, details.Art, details.Available, replacementDiscount, now);
        return Result.Success();
    }

    private Result<OptionGroup[]> BuildGroups(IReadOnlyList<OptionGroupInput> groups)
    {
        if (groups.Count > MaxGroups)
        {
            return CatalogErrors.OptionGroupInvalid;
        }

        var oldGroupIds = _groups.Select(group => group.Id).ToHashSet();
        var oldOptionIds = _groups.SelectMany(group => group.Options).Select(option => option.Id).ToHashSet();
        var replacement = new OptionGroup[groups.Count];
        for (var index = 0; index < replacement.Length; index++)
        {
            var input = groups[index];
            if (input?.Options is null)
            {
                return CatalogErrors.OptionGroupInvalid;
            }

            var keep = new HashSet<Guid>();
            if (input.Id is { } groupId && oldGroupIds.Remove(groupId))
            {
                keep.Add(groupId);
            }

            foreach (var option in input.Options)
            {
                if (option?.Id is { } optionId && oldOptionIds.Remove(optionId))
                {
                    keep.Add(optionId);
                }
            }

            var group = OptionGroup.Create(input, keep);
            if (group.IsFailure)
            {
                return group.Error;
            }

            replacement[index] = group.Value;
        }

        return replacement;
    }

    public void SetAvailable(bool available, DateTimeOffset now) => (Available, UpdatedAt) = (available, now);

    /// <summary>PATCH {discount: null}: ends the discount now. Idempotent.</summary>
    public void EndDiscount(DateTimeOffset now)
    {
        if (Discount is not null)
        {
            Discount = null;
            UpdatedAt = now;
        }
    }

    /// <summary>The discount that counts at <paramref name="now"/>, or null.</summary>
    public FoodDiscount? DiscountAt(DateTimeOffset now) => Discount?.IsActiveAt(now) == true ? Discount : null;

    /// <summary>What the customer pays for the food itself: the active discount price, else the base price.</summary>
    public long CustomerPriceAt(DateTimeOffset now) => DiscountAt(now)?.Price ?? Price;

    /// <summary>The job of B-25: drops an expired discount. True when something changed.</summary>
    public bool ClearExpiredDiscount(DateTimeOffset now)
    {
        if (Discount is null || Discount.IsActiveAt(now))
        {
            return false;
        }

        EndDiscount(now);
        return true;
    }

    /// <summary>Soft delete; idempotent.</summary>
    public void Delete(DateTimeOffset now)
    {
        if (DeletedAt is null)
        {
            DeletedAt = now;
            UpdatedAt = now;
        }
    }

    /// <summary>B-26: a new photo waits for review (replaces a pending one; keeps the approved URL).</summary>
    public void SubmitPhoto(Guid uploadId, DateTimeOffset now)
        => (PendingPhotoUploadId, ReviewedPhotoUploadId, PhotoSubmittedAt, PhotoStatus, PhotoRejectReason, UpdatedAt) =
            (uploadId, null, now, PhotoStatus.Pending, null, now);

    /// <returns><c>PHOTO_NOT_PENDING</c> when nothing waits for review.</returns>
    public Result ApprovePhoto(string publicUrl, DateTimeOffset now)
    {
        if (PhotoStatus != PhotoStatus.Pending || PendingPhotoUploadId is null)
        {
            return CatalogErrors.PhotoNotPending;
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(publicUrl);
        ReviewedPhotoUploadId = PendingPhotoUploadId;
        (PhotoUrl, PhotoStatus, PendingPhotoUploadId, PhotoRejectReason, UpdatedAt) = (publicUrl, PhotoStatus.Approved, null, null, now);
        return Result.Success();
    }

    /// <returns><c>PHOTO_NOT_PENDING</c> when nothing waits for review; the reason is trimmed, 1..200.</returns>
    public Result RejectPhoto(string reason, DateTimeOffset now)
    {
        if (PhotoStatus != PhotoStatus.Pending || PendingPhotoUploadId is null)
        {
            return CatalogErrors.PhotoNotPending;
        }

        var trimmed = reason?.Trim();
        if (trimmed is not { Length: > 0 and <= RejectReasonMaxLength })
        {
            return CommonErrors.Validation(new Dictionary<string, string[]> { ["rejectReason"] = ["A valid reason is required."] });
        }

        ReviewedPhotoUploadId = PendingPhotoUploadId;
        (PhotoStatus, PendingPhotoUploadId, PhotoRejectReason, UpdatedAt) = (PhotoStatus.Rejected, null, trimmed, now);
        return Result.Success();
    }
}
