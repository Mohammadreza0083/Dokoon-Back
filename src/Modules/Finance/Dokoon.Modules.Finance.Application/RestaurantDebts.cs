using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record RestaurantDebtDto(Guid RestaurantId, Guid CityId, string Name, long Outstanding,
    long? Cap, string Level, bool CashDisabled, DateTimeOffset? LastOffsetAt);

public sealed record RestaurantDebtPage(int Page, int PageSize, int Total, IReadOnlyList<RestaurantDebtDto> Items);

public sealed record ListRestaurantDebtsQuery(Guid ActorUserId, Guid? CityId, string? Level, string? Search, int Page, int PageSize)
    : IQuery<Result<RestaurantDebtPage>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed class ListRestaurantDebtsValidator : AbstractValidator<ListRestaurantDebtsQuery>
{
    public ListRestaurantDebtsValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.CityId).NotEqual(Guid.Empty);
        RuleFor(query => query.Level).Must(level => level is null or "any" or "warn" or "capped");
        RuleFor(query => query.Search).MaximumLength(80);
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class ListRestaurantDebtsHandler(IAdminCityScope scopes, IFrozenStatementStore store)
    : IQueryHandler<ListRestaurantDebtsQuery, Result<RestaurantDebtPage>>
{
    private static readonly Error CapsUnavailable = new("DEBT_CAPS_UNAVAILABLE", "Cash debt caps are not yet configured.",
        ErrorKind.Conflict);

    public async ValueTask<Result<RestaurantDebtPage>> Handle(ListRestaurantDebtsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null || query.CityId is { } requested && !scope.Allows(requested))
        {
            return CommonErrors.Forbidden;
        }

        if (query.Level is "warn" or "capped")
        {
            return CapsUnavailable;
        }

        var (total, rows) = await store.ListDebtsAsync(scope.CityId ?? query.CityId, query.Search?.Trim(),
            (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken);
        return new RestaurantDebtPage(query.Page, query.PageSize, total, rows.Select(row =>
            new RestaurantDebtDto(row.RestaurantId, row.CityId, row.Name, -row.Net, null, "ok", false,
                row.DebtCarriedIn > 0 && row.Net > -row.DebtCarriedIn ? row.FrozenAt : null)).ToArray());
    }
}
