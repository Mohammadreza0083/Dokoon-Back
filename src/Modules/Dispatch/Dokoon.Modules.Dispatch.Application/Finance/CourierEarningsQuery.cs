using System.Globalization;
using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Domain.Finance;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Finance;

public sealed record CourierEarningsQuery(string? Period) : IQuery<Result<CourierEarningsDto>>;

public sealed class CourierEarningsQueryValidator : AbstractValidator<CourierEarningsQuery>
{
    public CourierEarningsQueryValidator()
    {
        RuleFor(query => query.Period).Must(period => period is null or "today" or "week" or "month")
            .WithMessage("Choose today, week or month.");
    }
}

public sealed record CourierEarningsDto(string Period, long Total, int Trips, decimal Hours, long Avg, long Balance,
    long CashHeld, long LoghmechiOwes, IReadOnlyList<EarningsChartPoint> Chart);

public sealed record EarningsChartPoint(string Label, long Amount);
public sealed record CourierDeliveryIncome(DateTimeOffset AssignedAt, DateTimeOffset DeliveredAt, long Earn);
public sealed record CourierOpenBalance(long OwnEarnings, long OwnCash, long CashHeld);

public interface ICourierFinanceStore
{
    Task<IReadOnlyList<CourierDeliveryIncome>> DeliveriesAsync(Guid courierId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct);
    Task<CourierOpenBalance> OpenBalanceAsync(Guid courierId, DateTimeOffset through, CancellationToken ct);
    Task<IReadOnlyList<CourierSettlementDto>> SettlementsAsync(Guid beneficiaryId, bool isFleet, CancellationToken ct);
}

public sealed class CourierEarningsQueryHandler(ICourierFinanceStore store, ICurrentUser currentUser, TimeProvider clock)
    : IQueryHandler<CourierEarningsQuery, Result<CourierEarningsDto>>
{
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public async ValueTask<Result<CourierEarningsDto>> Handle(CourierEarningsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = clock.GetUtcNow();
        var localNow = TimeZoneInfo.ConvertTime(now, Tehran);
        var today = DateOnly.FromDateTime(localNow.DateTime);
        var period = request.Period ?? "week";
        var start = period switch
        {
            "today" => today,
            "week" => today.AddDays(-(((int)today.DayOfWeek + 1) % 7)),
            _ => StartOfPersianMonth(today),
        };
        var from = TimeZoneInfo.ConvertTimeToUtc(start.ToDateTime(TimeOnly.MinValue), Tehran);
        var deliveries = await store.DeliveriesAsync(currentUser.UserId, from, now, cancellationToken);
        var outstanding = await store.OpenBalanceAsync(currentUser.UserId, now, cancellationToken);
        var total = deliveries.Sum(row => row.Earn);
        var runTime = deliveries.Sum(row => Math.Max(0L, (row.DeliveredAt - row.AssignedAt).Ticks));
        var chart = new Dictionary<int, long>();
        foreach (var row in deliveries)
        {
            var delivered = TimeZoneInfo.ConvertTime(row.DeliveredAt, Tehran);
            var dayOffset = DateOnly.FromDateTime(delivered.DateTime).DayNumber - start.DayNumber;
            var key = period switch
            {
                "today" => delivered.Hour,
                "week" => dayOffset,
                _ => dayOffset / 7,
            };
            chart[key] = chart.GetValueOrDefault(key) + row.Earn;
        }

        var daysElapsed = today.DayNumber - start.DayNumber;
        var size = period switch
        {
            "today" => localNow.Hour + 1,
            "week" => daysElapsed + 1,
            _ => daysElapsed / 7 + 1,
        };
        var points = Enumerable.Range(0, size).Select(index => new EarningsChartPoint(
            period switch
            {
                "today" => new TimeOnly(index, 0).ToString("HH:mm", CultureInfo.InvariantCulture),
                "week" => PersianDay(start.AddDays(index)).ToString(CultureInfo.InvariantCulture),
                _ => FormattableString.Invariant($"{index * 7 + 1}-{Math.Min(index * 7 + 7, daysElapsed + 1)}"),
            }, chart.GetValueOrDefault(index))).ToArray();

        return new CourierEarningsDto(period, total, deliveries.Count,
            decimal.Round((decimal)runTime / TimeSpan.TicksPerHour, 2),
            deliveries.Count == 0 ? 0 : total / deliveries.Count,
            CourierBalance.Calculate(outstanding.OwnEarnings, outstanding.OwnCash),
            outstanding.CashHeld, outstanding.OwnEarnings, points);
    }

    private static DateOnly StartOfPersianMonth(DateOnly date)
        => date.AddDays(1 - PersianDay(date));

    private static int PersianDay(DateOnly date)
        => new PersianCalendar().GetDayOfMonth(date.ToDateTime(TimeOnly.MinValue));
}
