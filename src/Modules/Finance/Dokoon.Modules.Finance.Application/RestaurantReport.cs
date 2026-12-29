using System.Globalization;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Finance.Application;

public sealed record RestaurantReportDto(string Period, long Revenue, int Orders, long AvgOrder, int AvgPrepMinutes,
    IReadOnlyDictionary<string, string> Deltas, IReadOnlyList<ReportBucket> Chart, IReadOnlyList<ReportFood> TopFoods, long CourierRescueDiff = 0);
public sealed record ReportBucket(string Label, int Value);
public sealed record ReportFood(string Name, long Qty);

public sealed record GetRestaurantReportQuery(Guid ManagerId, string? Period) : IQuery<Result<RestaurantReportDto>>;

public sealed class GetRestaurantReportQueryValidator : AbstractValidator<GetRestaurantReportQuery>
{
    public GetRestaurantReportQueryValidator()
    {
        RuleFor(query => query.ManagerId).NotEmpty();
        RuleFor(query => query.Period).Must(period => period is "today" or "week" or "month");
    }
}

public sealed class GetRestaurantReportHandler(IRestaurantCatalog catalog, IRestaurantFinanceOrders orders, TimeProvider clock)
    : IQueryHandler<GetRestaurantReportQuery, Result<RestaurantReportDto>>
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public async ValueTask<Result<RestaurantReportDto>> Handle(GetRestaurantReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var restaurantId = await catalog.RestaurantOfManagerAsync(query.ManagerId, cancellationToken);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden;
        }

        var now = clock.GetUtcNow();
        var today = ToLocal(now).Date;
        var period = query.Period!;
        var calendar = new PersianCalendar();
        var start = period switch
        {
            "week" => today.AddDays(-((int)today.DayOfWeek + 1) % 7),
            "month" => today.AddDays(1 - calendar.GetDayOfMonth(today)),
            _ => today,
        };
        var previous = period switch
        {
            "week" => start.AddDays(-7),
            "month" => calendar.AddMonths(start, -1),
            _ => start.AddDays(-1),
        };
        var currentStart = ToUtc(start);
        var current = new Totals();
        var prior = new Totals();
        var bucketCount = period switch
        {
            "today" => 24,
            "week" => 7,
            _ => (calendar.GetDaysInMonth(calendar.GetYear(start), calendar.GetMonth(start)) + 6) / 7,
        };
        var chart = new int[bucketCount];
        var foods = new Dictionary<string, long>(StringComparer.Ordinal);
        await foreach (var order in orders.StreamAsync(restaurantId.Value, ToUtc(previous), now, includeLines: true, cancellationToken)
            .WithCancellation(cancellationToken))
        {
            if (order.DeliveredAt < currentStart)
            {
                prior.Add(order);
                continue;
            }

            current.Add(order);
            var delivered = ToLocal(order.DeliveredAt);
            var days = (delivered.Date - start).Days;
            var index = period switch { "today" => delivered.Hour, "week" => days, _ => days / 7 };
            chart[index]++;
            foreach (var line in order.Lines)
            {
                foods[line.Name] = foods.GetValueOrDefault(line.Name) + line.Quantity;
            }
        }

        var deltas = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["revenue"] = Difference(current.Revenue, prior.Revenue),
            ["orders"] = Difference(current.Count, prior.Count),
            ["avgOrder"] = Difference(current.AverageOrder, prior.AverageOrder),
            ["avgPrepMinutes"] = Difference(current.AveragePreparation, prior.AveragePreparation),
        };
        return new RestaurantReportDto(period, current.Revenue, current.Count, current.AverageOrder, current.AveragePreparation,
            deltas, chart.Select((value, i) => new ReportBucket((period == "today" ? i : i + 1)
                .ToString(CultureInfo.InvariantCulture), value)).ToArray(),
            foods.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).Take(10)
                .Select(pair => new ReportFood(pair.Key, pair.Value)).ToArray(), current.CourierRescueDiff);
    }

    private static DateTime ToLocal(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, Tehran).DateTime;
    private static DateTimeOffset ToUtc(DateTime local)
        => new(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Tehran));

    private static string Difference(long current, long previous)
        => (current - previous).ToString("+0;-0;0", CultureInfo.InvariantCulture);

    private sealed class Totals
    {
        private double preparationMinutes;
        private int prepared;
        public long Revenue { get; private set; }
        public long CourierRescueDiff { get; private set; }
        public int Count { get; private set; }
        public long AverageOrder => Count == 0 ? 0 : Revenue / Count;
        public int AveragePreparation => prepared == 0 ? 0 : (int)Math.Round(preparationMinutes / prepared);

        public void Add(FinanceOrder order)
        {
            Revenue += order.CustomerPays;
            CourierRescueDiff += order.CourierRescueDiff;
            Count++;
            if (order.AcceptedAt is { } accepted && order.ReadyAt is { } ready && ready >= accepted)
            {
                preparationMinutes += (ready - accepted).TotalMinutes;
                prepared++;
            }
        }
    }
}
