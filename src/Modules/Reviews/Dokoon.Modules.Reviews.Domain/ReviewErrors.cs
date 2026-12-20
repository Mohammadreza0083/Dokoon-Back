using Dokoon.SharedKernel;

namespace Dokoon.Modules.Reviews.Domain;

public static class ReviewErrors
{
    public static readonly Error FoodNotFound = new("NOT_FOUND", "Food not found.", ErrorKind.NotFound);
    public static readonly Error ReviewNotFound = new("NOT_FOUND", "Review not found.", ErrorKind.NotFound);
    public static readonly Error NotAllowed = new("REVIEW_NOT_ALLOWED", "A recent delivery of this food is required.", ErrorKind.Forbidden);
    public static readonly Error AlreadyReviewed = new("ALREADY_REVIEWED", "You have already reviewed this food.", ErrorKind.Conflict);
}
