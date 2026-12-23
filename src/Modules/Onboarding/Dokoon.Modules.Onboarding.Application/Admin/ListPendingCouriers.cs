using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public sealed record PendingCourierDocument(Guid Id, Guid TypeId, string Status, DateOnly? ExpiresAt);
public sealed record PendingCourierApplication(Guid Id, string Name, Guid? CityId, IReadOnlyList<PendingCourierDocument> Documents);
public sealed record PendingCourierPage(int Page, int PageSize, int Total, IReadOnlyList<PendingCourierApplication> Items);

public sealed record ListPendingCouriers(Guid ActorUserId, Guid? CityId, int Page, int PageSize)
    : IQuery<Result<PendingCourierPage>>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.Review;
}

public sealed class ListPendingCouriersValidator : AbstractValidator<ListPendingCouriers>
{
    public ListPendingCouriersValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.CityId).NotEqual(Guid.Empty);
        RuleFor(x => x.Page).InclusiveBetween(1, 10_000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class ListPendingCouriersHandler(IAdminCityScope scopes, IAdminCourierReviewStore reviews, IAdminCourierStore couriers)
    : IQueryHandler<ListPendingCouriers, Result<PendingCourierPage>>
{
    public async ValueTask<Result<PendingCourierPage>> Handle(ListPendingCouriers request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null || (request.CityId is { } cityId && !scope.Allows(cityId)))
        {
            return CommonErrors.Forbidden;
        }

        var (items, count) = await reviews.PendingPageAsync(scope.CityId ?? request.CityId,
            (request.Page - 1) * request.PageSize, request.PageSize, cancellationToken);
        var rows = new List<PendingCourierApplication>(items.Count);
        foreach (var item in items)
        {
            var documents = await couriers.DocumentsAsync(item.UserId, cancellationToken);
            rows.Add(new PendingCourierApplication(item.Id, item.Name, item.CityId,
                documents.Select(doc => new PendingCourierDocument(doc.Id, doc.DocTypeId,
                    doc.Status.ToString().ToLowerInvariant(), doc.ExpiresAt)).ToArray()));
        }

        return new PendingCourierPage(request.Page, request.PageSize, count, rows);
    }
}
