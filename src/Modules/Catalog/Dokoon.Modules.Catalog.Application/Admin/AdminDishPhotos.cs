using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Application.Panel;
using Dokoon.Modules.Catalog.Application.Photos;
using Dokoon.Modules.Catalog.Domain;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Admin;

public sealed record AdminDishPhoto(string Id, string DishName, Guid RestaurantId, string RestaurantName, string PhotoUrl,
    DateTimeOffset SubmittedAt, string Status, string? RejectReason, Guid CityId);
public sealed record AdminDishPhotoPage(int Page, int PageSize, int Total, IReadOnlyList<AdminDishPhoto> Items);
public sealed record AdminPhotoRow(Food Food, string RestaurantName, Guid CityId, Guid ManagerId);

public interface IAdminDishPhotos
{
    Task<(int Total, IReadOnlyList<AdminPhotoRow> Rows)> ListAsync(Guid? cityId, PhotoStatus status, int skip, int take,
        CancellationToken ct);
    Task<AdminPhotoRow?> FindAsync(Guid foodId, Guid uploadId, Guid? cityId, bool track, CancellationToken ct);
}

public sealed record ListAdminDishPhotosQuery(Guid ActorUserId, Guid? CityId, string Status, int Page, int PageSize)
    : IQuery<Result<AdminDishPhotoPage>>, IAdminRequest
{
    public string Permission => CatalogPermissions.PhotosReview;
}

public sealed record DecideAdminDishPhotoCommand(Guid ActorUserId, string Id, string? Decision, string? Reason)
    : ICommand<Result<AdminDishPhoto>>, IAdminRequest
{
    public string Permission => CatalogPermissions.PhotosReview;
}

public sealed class ListAdminDishPhotosQueryValidator : AbstractValidator<ListAdminDishPhotosQuery>
{
    public ListAdminDishPhotosQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.CityId).NotEqual(Guid.Empty);
        RuleFor(query => query.Status).Must(status => status is "PENDING" or "APPROVED" or "REJECTED");
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class DecideAdminDishPhotoCommandValidator : AbstractValidator<DecideAdminDishPhotoCommand>
{
    public DecideAdminDishPhotoCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).Must(id => PhotoSubmissionId.TryParse(id, out _, out _));
        RuleFor(command => command.Decision).Must(decision => decision is "APPROVE" or "REJECT");
        RuleFor(command => command.Reason).MaximumLength(Food.RejectReasonMaxLength);
        RuleFor(command => command.Reason).Must(reason => reason?.Trim().Length >= 5)
            .When(command => command.Decision == "REJECT");
    }
}

public sealed class AdminPhotoHandler(IAdminCityScope scopes, IAdminDishPhotos photos, IManagedMenu menu,
    IUploadQuery uploads, IImagePublisher publisher, IAdminAuditLog audit, TimeProvider clock)
    : IQueryHandler<ListAdminDishPhotosQuery, Result<AdminDishPhotoPage>>,
      ICommandHandler<DecideAdminDishPhotoCommand, Result<AdminDishPhoto>>
{
    public async ValueTask<Result<AdminDishPhotoPage>> Handle(ListAdminDishPhotosQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null || query.CityId is { } requested && !scope.Allows(requested))
        {
            return CommonErrors.Forbidden;
        }

        var status = query.Status switch
        {
            "APPROVED" => PhotoStatus.Approved,
            "REJECTED" => PhotoStatus.Rejected,
            _ => PhotoStatus.Pending,
        };
        var (total, rows) = await photos.ListAsync(scope.CityId ?? query.CityId, status,
            (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken);
        var items = new List<AdminDishPhoto>(rows.Count);
        foreach (var row in rows)
        {
            items.Add(await MapAsync(row, cancellationToken));
        }

        return new AdminDishPhotoPage(query.Page, query.PageSize, total, items);
    }

    public async ValueTask<Result<AdminDishPhoto>> Handle(DecideAdminDishPhotoCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        if (!PhotoSubmissionId.TryParse(command.Id, out var foodId, out var uploadId))
        {
            return CommonErrors.NotFound;
        }

        var candidate = await photos.FindAsync(foodId, uploadId, scope.CityId, track: false, cancellationToken);
        if (candidate is null)
        {
            return CommonErrors.NotFound;
        }

        await menu.LockAsync(candidate.Food.RestaurantId, cancellationToken);
        var row = await photos.FindAsync(foodId, uploadId, scope.CityId, track: true, cancellationToken);
        if (row is null)
        {
            return CommonErrors.NotFound;
        }

        if (row.Food.PendingPhotoUploadId != uploadId)
        {
            return CatalogErrors.PhotoNotPending;
        }

        var approve = command.Decision == "APPROVE";
        Result result;
        if (approve)
        {
            var published = await publisher.PublishAsync(uploadId, row.ManagerId, cancellationToken);
            result = published is null ? CatalogErrors.UploadUnknown : row.Food.ApprovePhoto(published.Medium.AbsoluteUri, clock.GetUtcNow());
        }
        else
        {
            result = row.Food.RejectPhoto(command.Reason!, clock.GetUtcNow());
        }

        if (result.IsFailure)
        {
            return result.Error;
        }

        await audit.WriteAsync(command.ActorUserId, approve ? "restaurant.photo.approved" : "restaurant.photo.rejected",
            command.Id, cancellationToken);
        return await MapAsync(row, cancellationToken);
    }

    private async ValueTask<AdminDishPhoto> MapAsync(AdminPhotoRow row, CancellationToken ct)
    {
        var food = row.Food;
        var id = food.PendingPhotoUploadId ?? food.ReviewedPhotoUploadId ?? food.Id;
        var url = food.PhotoStatus == PhotoStatus.Approved ? food.PhotoUrl
            : (await uploads.SignedUrlAsync(id, row.ManagerId, ct))?.AbsoluteUri;
        return new AdminDishPhoto(PhotoSubmissionId.Create(food.Id, id), food.Name, food.RestaurantId, row.RestaurantName, url ?? "", food.PhotoSubmittedAt ?? food.UpdatedAt,
            food.PhotoStatus.ToString().ToUpperInvariant(), food.PhotoRejectReason, row.CityId);
    }
}

internal static class PhotoSubmissionId
{
    public static string Create(Guid foodId, Guid uploadId) => $"{foodId:N}{uploadId:N}";

    public static bool TryParse(string? value, out Guid foodId, out Guid uploadId)
    {
        foodId = Guid.Empty;
        uploadId = Guid.Empty;
        return value is { Length: 64 } && Guid.TryParseExact(value.AsSpan(0, 32), "N", out foodId)
            && Guid.TryParseExact(value.AsSpan(32, 32), "N", out uploadId) && foodId != Guid.Empty && uploadId != Guid.Empty;
    }
}