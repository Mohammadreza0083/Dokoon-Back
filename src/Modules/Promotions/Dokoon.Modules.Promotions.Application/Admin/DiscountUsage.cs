using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Promotions.Application.Admin;

public sealed record ListDiscountUsageQuery(Guid ActorUserId, Guid Id, int Page, int PageSize)
    : IQuery<Result<PromoOrderUsagePage>>, IAdminRequest
{
    public string Permission => DiscountAdminPolicy.Manage;
}

public sealed class ListDiscountUsageQueryValidator : AbstractValidator<ListDiscountUsageQuery>
{
    public ListDiscountUsageQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Id).NotEmpty();
        RuleFor(query => query.Page).InclusiveBetween(1, 10_000);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class DiscountUsageHandler(IAdminCityScope scopes, IAdminDiscountCodes codes, IPromoOrderUsage orders)
    : IQueryHandler<ListDiscountUsageQuery, Result<PromoOrderUsagePage>>
{
    public async ValueTask<Result<PromoOrderUsagePage>> Handle(ListDiscountUsageQuery query, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        if (await codes.FindAsync(query.Id, scope, cancellationToken) is null)
        {
            return CommonErrors.NotFound;
        }

        return await orders.ListAsync(query.Id, scope.CityId, (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken);
    }
}
