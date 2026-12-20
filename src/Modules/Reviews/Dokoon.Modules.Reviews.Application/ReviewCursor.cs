using Dokoon.BuildingBlocks.Application.Paging;

namespace Dokoon.Modules.Reviews.Application;

public static class ReviewCursor
{
    public const int PageSize = 20;

    public static string Encode(ReviewDto review)
        => CursorCodec.Encode(new CursorPosition(review.CreatedAt, review.Id));

    public static bool TryDecode(string? cursor, out CursorPosition position)
        => CursorCodec.TryDecode(cursor, out position) && position.Id != Guid.Empty;
}
