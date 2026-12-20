using Dokoon.SharedKernel;

namespace Dokoon.Modules.Reviews.Domain;

public sealed class FoodReview : AggregateRoot<Guid>
{
    public const int MaxTextLength = 500;

    public Guid FoodId { get; private set; }
    public Guid RestaurantId { get; private set; }
    public Guid UserId { get; private set; }
    public string AuthorName { get; private set; } = string.Empty;
    public int Stars { get; private set; }
    public string? Text { get; private set; }
    public ReviewStatus Status { get; private set; }
    public string[] Flags { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }

    private FoodReview() { }

    public static FoodReview Submit(Guid foodId, Guid restaurantId, Guid userId, string authorName, int stars, string? text,
        ReviewFlags flags, bool autoApprove, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(flags);
        ArgumentOutOfRangeException.ThrowIfLessThan(stars, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stars, 5);
        var names = new List<string>(3);
        if (flags.BannedTerm) names.Add("banned_term");
        if (flags.Phone) names.Add("phone");
        if (flags.Link) names.Add("link");

        return new FoodReview
        {
            Id = Ids.New(),
            FoodId = foodId,
            RestaurantId = restaurantId,
            UserId = userId,
            AuthorName = authorName,
            Stars = stars,
            Text = text,
            Status = autoApprove && !flags.Any ? ReviewStatus.Approved : ReviewStatus.Pending,
            Flags = names.ToArray(),
            CreatedAt = now,
        };
    }

    public void Approve() => Status = ReviewStatus.Approved;
    public void Reject() => Status = ReviewStatus.Rejected;
    public void Remove() => Status = ReviewStatus.Removed;
}
