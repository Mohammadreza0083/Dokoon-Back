// TDD skeleton (E4): signatures only; FoodPhotoReviewTests define the behavior.
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Photos;

public static class CatalogPermissions
{
    /// <summary>Approve or reject food photos (B-26). Also listed in Identity's AdminPermissions.All.</summary>
    public const string PhotosReview = "catalog.photos.review";
}

/// <summary>
/// Admin review of a pending food photo (no HTTP in E4; B-52 adds it). Approve publishes the upload through
/// Media's IImagePublisher and stores the 640 URL; reject stores the reason (1..200). Unknown food is
/// NOT_FOUND, nothing pending is PHOTO_NOT_PENDING.
/// </summary>
public sealed record ReviewFoodPhotoCommand(Guid ActorUserId, Guid FoodId, bool Approve, string? RejectReason) : ICommand<Result>, IAdminRequest
{
    public string? Permission => CatalogPermissions.PhotosReview;
}

public sealed class ReviewFoodPhotoHandler : ICommandHandler<ReviewFoodPhotoCommand, Result>
{
    public ValueTask<Result> Handle(ReviewFoodPhotoCommand command, CancellationToken cancellationToken) => throw new NotImplementedException();
}
