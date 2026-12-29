using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public static class FinanceAdminPolicy
{
    public const string Manage = "payments.manage";
}

public sealed record CommissionRowDto(string FulfillmentType, string? DeliveryProvider, int Orders, long GrossTotal,
    long Commission, long LoghmechiCourierFees, long CourierCommission = 0);
public sealed record CommissionTotalDto(int Orders, long GrossTotal, long Commission, long CourierCommission = 0);
public sealed record CommissionReportDto(DateOnly From, DateOnly To, IReadOnlyList<CommissionRowDto> Rows, CommissionTotalDto Total);

public sealed record GetCommissionReportQuery(Guid ActorUserId, Guid? CityId, Guid? RestaurantId, DateOnly? From, DateOnly? To)
    : IQuery<Result<CommissionReportDto>>, IAdminRequest
{
    public string Permission => FinanceAdminPolicy.Manage;
}

public sealed class GetCommissionReportQueryValidator : AbstractValidator<GetCommissionReportQuery>
{
    public GetCommissionReportQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.CityId).NotEqual(Guid.Empty);
        RuleFor(query => query.RestaurantId).NotEqual(Guid.Empty);
        RuleFor(query => query.From).Must(from => from is { } day && day > DateOnly.MinValue);
        RuleFor(query => query.To).Must((query, to) => to is { } last && last < DateOnly.MaxValue && query.From is { } first
            && last.DayNumber - first.DayNumber is >= 0 and < 366);
    }
}

public sealed class GetCommissionReportHandler(IAdminCityScope scopes,
    ICommissionOrderReads orders) : IQueryHandler<GetCommissionReportQuery, Result<CommissionReportDto>>
{
    public async ValueTask<Result<CommissionReportDto>> Handle(GetCommissionReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var scope = await scopes.GetAsync(query.ActorUserId, cancellationToken);
        if (scope is null || query.CityId is { } requested && !scope.Allows(requested))
        {
            return CommonErrors.Forbidden;
        }

        return await CommissionReportReader.ReadAsync(orders, query, scope.CityId ?? query.CityId, cancellationToken);
    }
}

/// <summary>The one calculation behind both the commission screen and its spreadsheet export.</summary>
internal static class CommissionReportReader
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public static async Task<CommissionReportDto> ReadAsync(ICommissionOrderReads orders, GetCommissionReportQuery query,
        Guid? cityId, CancellationToken ct)
    {
        var from = query.From!.Value;
        var to = query.To!.Value;
        var summaries = await orders.SummarizeAsync(cityId, query.RestaurantId, StartOfDay(from),
            StartOfDay(to.AddDays(1)), ct);
        var rows = summaries.Select(row => new CommissionRowDto(row.Fulfillment == "pickup" ? "PICKUP" : "DELIVERY",
                row.Fulfillment == "pickup" ? null : row.CourierMode switch
                {
                    "loghmechi" => "LOGHMECHI",
                    "own" => "RESTAURANT",
                    _ => null,
                },
                row.Orders, row.GrossTotal, row.Commission, row.LoghmechiCourierFees, row.CourierCommission))
            .OrderBy(row => row.FulfillmentType, StringComparer.Ordinal)
            .ThenBy(row => row.DeliveryProvider, StringComparer.Ordinal).ToArray();
        return new CommissionReportDto(from, to, rows,
            new CommissionTotalDto(rows.Sum(row => row.Orders), rows.Sum(row => row.GrossTotal), rows.Sum(row => row.Commission), rows.Sum(row => row.CourierCommission)));
    }

    private static DateTimeOffset StartOfDay(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        while (Tehran.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, Tehran));
    }
}
