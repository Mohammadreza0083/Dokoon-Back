using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Reviews.Application;

public sealed record ModerationDto(bool AutoApproveDeliveredOrders, string[] BannedWords);
public sealed record QueueItem(Guid Id, Guid RestaurantId, int Rating, string Text, DateTimeOffset SubmittedAt, string Status);
public sealed record QueuePage(QueueItem[] Items, string? NextCursor);

public interface IAdminReviews
{
    Task<QueuePage> ListAsync(ReviewQueueQuery request, Guid? cityId, CancellationToken ct);
    Task<Result> DecideAsync(DecideReview request, Guid? cityId, CancellationToken ct);
    Task<ModerationDto> GetAsync(CancellationToken ct);
    Task<ModerationDto> ReplaceAsync(ModerationDto input, CancellationToken ct);
}

public sealed record ReviewQueueQuery(Guid ActorUserId, string? Status, int Limit, string? Cursor) : IQuery<Result<QueuePage>>, IAdminRequest
{
    public string Permission => "reviews.manage";
}

public sealed class ReviewQueueQueryValidator : AbstractValidator<ReviewQueueQuery>
{
    public ReviewQueueQueryValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Status).Must(x => x is null or "approved" or "pending" or "rejected" or "removed");
        RuleFor(x => x.Limit).InclusiveBetween(1, 100);
        RuleFor(x => x.Cursor).Must(x => x is null || ReviewCursor.TryDecode(x, out _));
    }
}

public sealed class ReviewQueueQueryHandler(IAdminCityScope scope, IAdminReviews reviews) : IQueryHandler<ReviewQueueQuery, Result<QueuePage>>
{
    public async ValueTask<Result<QueuePage>> Handle(ReviewQueueQuery request, CancellationToken cancellationToken)
    {
        var access = await scope.GetAsync(request.ActorUserId, cancellationToken);
        if (access is null) return CommonErrors.Forbidden;
        return await reviews.ListAsync(request, access.CityId, cancellationToken);
    }
}

public sealed record DecideReview(Guid ActorUserId, Guid Id, string Decision, string Reason) : ICommand<Result>, IAdminRequest, INonTransactionalCommand
{
    public string Permission => "reviews.manage";
}

public sealed class DecideReviewValidator : AbstractValidator<DecideReview>
{
    public DecideReviewValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Decision).Must(x => x is "approve" or "reject" or "remove");
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
    }
}

public sealed class DecideReviewHandler(IAdminCityScope scope, IAdminReviews reviews) : ICommandHandler<DecideReview, Result>
{
    public async ValueTask<Result> Handle(DecideReview request, CancellationToken cancellationToken)
    {
        var access = await scope.GetAsync(request.ActorUserId, cancellationToken);
        if (access is null) return CommonErrors.Forbidden;
        return await reviews.DecideAsync(request, access.CityId, cancellationToken);
    }
}

public sealed record ReadModeration(Guid ActorUserId) : IQuery<Result<ModerationDto>>, IAdminRequest
{
    public string Permission => "reviews.manage";
}

public sealed class ReadModerationValidator : AbstractValidator<ReadModeration>
{
    public ReadModerationValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
    }
}

public sealed class ReadModerationHandler(IAdminCityScope scope, IAdminReviews reviews) : IQueryHandler<ReadModeration, Result<ModerationDto>>
{
    public async ValueTask<Result<ModerationDto>> Handle(ReadModeration request, CancellationToken cancellationToken)
    {
        var access = await scope.GetAsync(request.ActorUserId, cancellationToken);
        if (access is not { CityId: null }) return CommonErrors.Forbidden;
        return await reviews.GetAsync(cancellationToken);
    }
}

public sealed record SetModeration(Guid ActorUserId, ModerationDto Settings) : ICommand<Result<ModerationDto>>, IAdminRequest
{
    public string Permission => "reviews.manage";
}

public sealed class SetModerationValidator : AbstractValidator<SetModeration>
{
    public SetModerationValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Settings).NotNull();
        RuleFor(x => x.Settings.BannedWords).Must(words => words is { Length: <= 1000 }
            && words.All(w => !string.IsNullOrWhiteSpace(w) && w.Length <= 64 && ReviewTextNormalizer.Normalize(w).Length > 0)
            && words.Select(ReviewTextNormalizer.Normalize).Distinct(StringComparer.Ordinal).Count() == words.Length)
            .When(x => x.Settings is not null);
    }
}

public sealed class SetModerationHandler(IAdminCityScope scope, IAdminReviews reviews) : ICommandHandler<SetModeration, Result<ModerationDto>>
{
    public async ValueTask<Result<ModerationDto>> Handle(SetModeration request, CancellationToken cancellationToken)
    {
        var access = await scope.GetAsync(request.ActorUserId, cancellationToken);
        if (access is not { CityId: null }) return CommonErrors.Forbidden;
        return await reviews.ReplaceAsync(request.Settings, cancellationToken);
    }
}
