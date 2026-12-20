// TDD skeleton (E9)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Reviews.Domain;

public sealed class FoodReview : AggregateRoot<Guid>
{
    public Guid FoodId { get; private set; }
    public Guid RestaurantId { get; private set; }
    public Guid UserId { get; private set; }
    public string AuthorName { get; private set; } = string.Empty;
    public int Stars { get; private set; }
    public string? Text { get; private set; }
    public ReviewStatus Status { get; private set; }
    public string[] Flags { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }

    public static FoodReview Submit(Guid foodId, Guid restaurantId, Guid userId, string authorName, int stars, string? text,
        ReviewFlags flags, bool autoApprove, DateTimeOffset now) => throw new NotImplementedException();
}
