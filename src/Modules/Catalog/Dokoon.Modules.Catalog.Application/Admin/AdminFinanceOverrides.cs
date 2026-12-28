using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Admin;

public sealed record AdminFinanceOverrideRow(Guid RestaurantId, string Name, Guid CityId, decimal? CommissionRate, long? DebtCap);
public sealed record AdminFinanceOverridePage(int Page, int PageSize, int Total, IReadOnlyList<AdminFinanceOverrideRow> Items);

public sealed record ListAdminFinanceOverrides(Guid ActorUserId, string? Search, int Page, int PageSize)
    : IQuery<Result<AdminFinanceOverridePage>>, IAdminRequest
{
    public string Permission => RestaurantAdminPolicy.Finance;
}

public sealed class ListAdminFinanceOverridesValidator : AbstractValidator<ListAdminFinanceOverrides>
{
    public ListAdminFinanceOverridesValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Search).MaximumLength(80);
        RuleFor(query => query.Page).InclusiveBetween(1, 100_000);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class ListAdminFinanceOverridesHandler(IAdminCityScope scopes, IAdminRestaurants restaurants)
    : IQueryHandler<ListAdminFinanceOverrides, Result<AdminFinanceOverridePage>>
{
    public async ValueTask<Result<AdminFinanceOverridePage>> Handle(ListAdminFinanceOverrides request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is not { CityId: null })
        {
            return CommonErrors.Forbidden;
        }

        var (total, rows) = await restaurants.ListFinanceOverridesAsync(request.Search,
            (request.Page - 1) * request.PageSize, request.PageSize, cancellationToken);
        return new AdminFinanceOverridePage(request.Page, request.PageSize, total, rows);
    }
}
