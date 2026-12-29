using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Realtime;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Payments.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Dokoon.Modules.Finance.Infrastructure;

public sealed partial class RestaurantDebtPaymentConsumer(FinanceDbContext db, IFrozenStatementStore statements,
    RestaurantDebtReader debts, IRestaurantCatalog catalog, GetRestaurantDebtHandler balance, IRealtimeBus realtime,
    ILogger<RestaurantDebtPaymentConsumer> logger) : IIntegrationEventConsumer<RestaurantDebtPaid>
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task HandleAsync(RestaurantDebtPaid integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await statements.LockAsync(integrationEvent.RestaurantId, ct);
            if (await db.DebtPayments.AnyAsync(payment => payment.PaymentId == integrationEvent.PaymentId, ct))
            {
                return;
            }

            var balances = await debts.ReadAsync(integrationEvent.RestaurantId, null, ct, includeNonDebt: true);
            var fallbackCity = balances.Count == 0
                ? (await catalog.GetForCheckoutAsync(integrationEvent.RestaurantId, ct))?.CityId
                    ?? throw new InvalidOperationException("Cannot determine a city for a verified debt payment.")
                : balances[0].CityId;
            var allocations = DebtPaymentAllocation.Allocate(integrationEvent.AmountToman,
                balances.Select(row => new CityDebt(row.CityId, row.Outstanding)).ToArray(), fallbackCity);
            db.DebtPayments.AddRange(allocations.Select(allocation => DebtPayment.Record(integrationEvent.PaymentId,
                integrationEvent.RestaurantId, allocation.Key, allocation.Value, integrationEvent.OccurredAt)));
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        var payload = await balance.ReadAsync(integrationEvent.RestaurantId, ct);
        try
        {
            await realtime.PublishAsync(RealtimeChannels.Restaurant(integrationEvent.RestaurantId),
                new RealtimeEvent("debt.updated", JsonSerializer.SerializeToElement(payload, Web)), ct);
        }
        catch (RedisException error)
        {
            LogUndelivered(integrationEvent.RestaurantId, error.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Realtime debt frame for restaurant {RestaurantId} was not delivered ({ErrorType})")]
    private partial void LogUndelivered(Guid restaurantId, string errorType);
}
