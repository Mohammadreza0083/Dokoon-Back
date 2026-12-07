using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Application.Panel;
using Dokoon.Modules.Catalog.Domain;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Media.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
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

public sealed record SubmitFoodPhotoCommand(Guid ManagerId, Guid FoodId, Guid? UploadId) : ICommand<Result>;

public sealed class SubmitFoodPhotoValidator : AbstractValidator<SubmitFoodPhotoCommand>
{
    public SubmitFoodPhotoValidator()
    {
        RuleFor(c => c.ManagerId).NotEmpty();
        RuleFor(c => c.FoodId).NotEmpty();
        RuleFor(c => c.UploadId).Must(id => id is { } uploadId && uploadId != Guid.Empty);
    }
}

public sealed class ReviewFoodPhotoValidator : AbstractValidator<ReviewFoodPhotoCommand>
{
    public ReviewFoodPhotoValidator()
    {
        RuleFor(c => c.ActorUserId).NotEmpty();
        RuleFor(c => c.FoodId).NotEmpty();
        RuleFor(c => c.RejectReason).MaximumLength(Food.RejectReasonMaxLength);
        RuleFor(c => c.RejectReason).NotEmpty().When(c => !c.Approve);
    }
}

public sealed record PhotoOwner(Guid RestaurantId, Guid ManagerId);

public interface IPhotoOwners
{
    Task<PhotoOwner?> FindAsync(Guid foodId, CancellationToken ct);
}

public sealed class SubmitFoodPhotoHandler(IManagedRestaurants restaurants, IManagedMenu menu, IUploadQuery uploads, TimeProvider clock)
    : ICommandHandler<SubmitFoodPhotoCommand, Result>
{
    public async ValueTask<Result> Handle(SubmitFoodPhotoCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        await menu.LockAsync(restaurant.Id, cancellationToken);
        var food = await menu.FindFoodAsync(restaurant.Id, command.FoodId, cancellationToken);
        if (food is null)
        {
            return CommonErrors.NotFound;
        }

        var uploadId = command.UploadId!.Value;
        if (await uploads.GetOwnedAsync(uploadId, command.ManagerId, cancellationToken) is null)
        {
            return CatalogErrors.UploadUnknown;
        }

        food.SubmitPhoto(uploadId, clock.GetUtcNow());
        return Result.Success();
    }
}

public sealed class ReviewFoodPhotoHandler(IPhotoOwners owners, IManagedMenu menu, IImagePublisher publisher, TimeProvider clock)
    : ICommandHandler<ReviewFoodPhotoCommand, Result>
{
    public async ValueTask<Result> Handle(ReviewFoodPhotoCommand command, CancellationToken cancellationToken)
    {
        var owner = await owners.FindAsync(command.FoodId, cancellationToken);
        if (owner is null)
        {
            return CommonErrors.NotFound;
        }

        await menu.LockAsync(owner.RestaurantId, cancellationToken);
        var food = await menu.FindFoodAsync(owner.RestaurantId, command.FoodId, cancellationToken);
        if (food is null)
        {
            return CommonErrors.NotFound;
        }

        if (food.PendingPhotoUploadId is not { } uploadId)
        {
            return CatalogErrors.PhotoNotPending;
        }

        if (!command.Approve)
        {
            return food.RejectPhoto(command.RejectReason!, clock.GetUtcNow());
        }

        var published = await publisher.PublishAsync(uploadId, owner.ManagerId, cancellationToken);
        return published is null ? CatalogErrors.UploadUnknown : food.ApprovePhoto(published.Medium.AbsoluteUri, clock.GetUtcNow());
    }
}
