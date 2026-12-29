using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Promotions.Domain.Promos;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Promotions.Application.Admin;

public static class DiscountAdminPolicy
{
    public const string Manage = "campaigns.manage";
}

public sealed record AdminDiscountInput(string? Code, string? Payer, Guid? RestaurantId, string? Type, long? Value,
    long? Cap, long? MinOrder, int? UsageLimit, int? PerUserLimit, DateOnly? ExpiresDay);
public sealed record PreviewDiscountInput(string? Payer, string? Type, long? Value, long? Cap);
public sealed record DiscountPreview(long ItemsTotal, long DeliveryFee, long Discount, long CustomerPays, decimal CommissionRate,
    long Commission, long RestaurantShare, long LoghmechiCost);
public sealed record AdminDiscountCode(Guid Id, string Code, string Kind, string Payer, string Type, long Value,
    long? Cap, long? MinOrder, int UsageLimit, int PerUserLimit, int Used, DateOnly ExpiresDay, bool Enabled);
public sealed record AdminDiscountPage(int Page, int PageSize, int Total, IReadOnlyList<AdminDiscountCode> Items);

public interface IAdminDiscountCodes
{
    Task<(int Total, IReadOnlyList<(PromoCode Code, int Used)> Rows)> ListAsync(AdminCityScope scope, Guid? cityFilter,
        string? search, int skip, int take, CancellationToken ct);
    Task<(PromoCode Code, int Used)?> FindAsync(Guid id, AdminCityScope scope, CancellationToken ct);
    Task<bool> TryAddAsync(PromoCode code, CancellationToken ct);
}

public sealed record ListAdminDiscountsQuery(Guid ActorUserId, Guid? CityId, string? Kind, string? Search, int Page, int PageSize)
    : IQuery<Result<AdminDiscountPage>>, IAdminRequest
{
    public string Permission => DiscountAdminPolicy.Manage;
}

public sealed record PreviewAdminDiscountQuery(Guid ActorUserId, PreviewDiscountInput Input)
    : IQuery<Result<DiscountPreview>>, IAdminRequest
{
    public string Permission => DiscountAdminPolicy.Manage;
}

public sealed record CreateAdminDiscountCommand(Guid ActorUserId, AdminDiscountInput Input)
    : ICommand<Result<AdminDiscountCode>>, IAdminRequest
{
    public string Permission => DiscountAdminPolicy.Manage;
}

public sealed record SetAdminDiscountStatusCommand(Guid ActorUserId, Guid Id, bool? Enabled)
    : ICommand<Result<AdminDiscountCode>>, IAdminRequest
{
    public string Permission => DiscountAdminPolicy.Manage;
}

public sealed class ListAdminDiscountsQueryValidator : AbstractValidator<ListAdminDiscountsQuery>
{
    public ListAdminDiscountsQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.CityId).NotEqual(Guid.Empty);
        RuleFor(query => query.Kind).Must(kind => kind is null or "CAMPAIGN" or "PERSONAL_REFUND");
        RuleFor(query => query.Search).MaximumLength(20);
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class PreviewAdminDiscountQueryValidator : AbstractValidator<PreviewAdminDiscountQuery>
{
    public PreviewAdminDiscountQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Input.Payer).Must(payer => payer is "LOGHMECHI" or "RESTAURANT");
        RuleFor(query => query.Input.Type).Must(type => type is "PERCENT" or "AMOUNT");
        RuleFor(query => query.Input.Value).Must((query, amount) => amount is >= 1 && (query.Input.Type != "PERCENT" || amount <= 90));
        RuleFor(query => query.Input.Cap).GreaterThanOrEqualTo(1);
    }
}

public sealed class CreateAdminDiscountCommandValidator : AbstractValidator<CreateAdminDiscountCommand>
{
    public CreateAdminDiscountCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Input.Code).Matches("^[A-Z0-9]{4,20}$").NotEmpty();
        RuleFor(command => command.Input.Payer).Must(payer => payer is "LOGHMECHI" or "RESTAURANT");
        RuleFor(command => command.Input.RestaurantId).Must(id => id is { } value && value != Guid.Empty)
            .When(command => command.Input.Payer == "RESTAURANT");
        RuleFor(command => command.Input.Type).Must(type => type is "PERCENT" or "AMOUNT");
        RuleFor(command => command.Input.Value).Must((command, value) =>
            value is >= 1 && (command.Input.Type != "PERCENT" || value <= 90));
        RuleFor(command => command.Input.Cap).GreaterThanOrEqualTo(1);
        RuleFor(command => command.Input.MinOrder).GreaterThanOrEqualTo(0);
        RuleFor(command => command.Input.UsageLimit).NotNull().InclusiveBetween(1, 1_000_000);
        RuleFor(command => command.Input.PerUserLimit).NotNull().InclusiveBetween(1, 1_000);
        RuleFor(command => command.Input.ExpiresDay).NotNull().LessThan(DateOnly.MaxValue);
    }
}

public sealed class SetAdminDiscountStatusCommandValidator : AbstractValidator<SetAdminDiscountStatusCommand>
{
    public SetAdminDiscountStatusCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Enabled).NotNull();
    }
}

public sealed class DiscountAdminHandler(IAdminCityScope scopes, IAdminDiscountCodes store, TimeProvider clock)
    : IQueryHandler<ListAdminDiscountsQuery, Result<AdminDiscountPage>>,
      IQueryHandler<PreviewAdminDiscountQuery, Result<DiscountPreview>>,
      ICommandHandler<CreateAdminDiscountCommand, Result<AdminDiscountCode>>,
      ICommandHandler<SetAdminDiscountStatusCommand, Result<AdminDiscountCode>>
{
    private static readonly Error CodeTaken = new("CODE_TAKEN", "The code already exists.", ErrorKind.Conflict);
    private static readonly Error RestaurantFundingUnavailable = new("FUNDING_UNAVAILABLE",
        "Restaurant-funded discounts require the restaurant settlement ledger.", ErrorKind.Conflict);
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public async ValueTask<Result<AdminDiscountPage>> Handle(ListAdminDiscountsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        if (query.Kind == "PERSONAL_REFUND")
        {
            return new AdminDiscountPage(query.Page, query.PageSize, 0, []);
        }

        var search = query.Search is null ? null : PromoCode.NormalizeInput(query.Search);
        var (total, rows) = await store.ListAsync(scope, scope.CityId ?? query.CityId, search,
            (query.Page - 1) * query.PageSize, query.PageSize, cancellationToken);
        return new AdminDiscountPage(query.Page, query.PageSize, total, rows.Select(row => Map(row.Code, row.Used)).ToArray());
    }

    public async ValueTask<Result<DiscountPreview>> Handle(PreviewAdminDiscountQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await scopes.GetAsync(query.ActorUserId, cancellationToken) is null)
        {
            return CommonErrors.Forbidden;
        }

        const long items = 500_000;
        const long fee = 50_000;
        const decimal defaultRate = 12m;
        var input = query.Input;
        var discount = PromoCode.ComputeDiscount(Kind(input.Type), input.Value!.Value, input.Cap, items);
        var loghmechiCost = input.Payer == "LOGHMECHI" ? discount : 0;
        var gross = items + fee - discount + loghmechiCost;
        var commission = FinanceCommission.Amount(gross - fee, defaultRate);
        return new DiscountPreview(items, fee, discount, items + fee - discount, defaultRate, commission, gross - commission, loghmechiCost);
    }

    public async ValueTask<Result<AdminDiscountCode>> Handle(CreateAdminDiscountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var input = command.Input;
        if (input.Payer == "RESTAURANT")
        {
            return RestaurantFundingUnavailable;
        }

        var now = clock.GetUtcNow();
        var lastDay = input.ExpiresDay!.Value;
        if (lastDay < LocalDay(now) || lastDay.Year > 9998)
        {
            return CommonErrors.BadRequest;
        }

        var end = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue), Tehran));
        var promo = PromoCode.CreateCampaign(input.Code!, Kind(input.Type), input.Value!.Value, input.Cap, input.MinOrder,
            input.UsageLimit!.Value, input.PerUserLimit!.Value, now, end, scope.CityId);
        if (promo.IsFailure)
        {
            return promo.Error;
        }

        return await store.TryAddAsync(promo.Value, cancellationToken) ? Map(promo.Value, 0) : CodeTaken;
    }

    public async ValueTask<Result<AdminDiscountCode>> Handle(SetAdminDiscountStatusCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var scope = await scopes.GetAsync(command.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var row = await store.FindAsync(command.Id, scope, cancellationToken);
        if (row is not { } found)
        {
            return CommonErrors.NotFound;
        }

        var result = found.Code.SetActive(command.Enabled!.Value, clock.GetUtcNow());
        return result.IsSuccess ? Map(found.Code, found.Used) : result.Error;
    }

    private static string Kind(string? type) => type == "PERCENT" ? "percent" : "fixed";

    private static DateOnly LocalDay(DateTimeOffset utc)
        => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Tehran).DateTime);

    private static AdminDiscountCode Map(PromoCode code, int used)
        => new(code.Id, code.Code, "CAMPAIGN", "LOGHMECHI", code.Kind == "percent" ? "PERCENT" : "AMOUNT", code.Value,
            code.MaxDiscount, code.MinItemsTotal, code.TotalLimit ?? 1_000_000, code.PerUserLimit, used,
            LocalDay(code.EndsAt.AddTicks(-1)), code.Active);
}
