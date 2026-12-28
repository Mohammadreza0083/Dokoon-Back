using System.Globalization;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Domain;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Ordering.Infrastructure;

/// <summary>Strict checkout evaluation for placement, reusing the quote rules.</summary>
public sealed class OrderCheckoutEvaluator(IRestaurantCatalog catalog, ICustomerAddressQuery addresses,
    IServiceAreaQuery areas, IPaymentAvailability payment, IPromoEvaluator promotions, ICustomerOrderHistory history,
    IRestaurantCashDebtGate? debtGate = null, IOrderPausePolicy? pauses = null) : IOrderCheckoutEvaluator
{
    public async Task<Result<EvaluatedCheckout>> EvaluateAsync(Guid userId, CheckoutDraft draft, CancellationToken ct)
    {
        var evaluated = await CheckoutEvaluation.EvaluateAsync(userId, draft, catalog, addresses, areas, payment,
            promotions, ct, history, debtGate, pauses);
        if (evaluated.IsFailure)
        {
            return evaluated.Error;
        }

        if (draft.PayMethod == Order.Cash && evaluated.Value.CashBlockedByDebt)
        {
            return OrderingErrors.CashNotAllowed;
        }

        var details = await catalog.OrderInfoAsync(evaluated.Value.Restaurant.Id, ct);
        return details is null
            ? CommonErrors.NotFound
            : new EvaluatedCheckout(evaluated.Value.Quote, evaluated.Value.Restaurant, details, evaluated.Value.Address, evaluated.Value.Promotion);
    }
}

/// <summary>Allocates the next order number and stages the aggregate; the unit of work commits it.</summary>
public sealed class OrderPlacementWriter(OrderingDbContext db) : IOrderPlacementWriter
{
    public async Task<IAsyncDisposable> LockCustomerAsync(Guid customerId, CancellationToken ct)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var key = $"ordering:place:{customerId:N}";
            await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    public async Task<string> NextNumberAsync(CancellationToken ct)
    {
        var number = await db.Database
            .SqlQuery<long>($"SELECT nextval('ordering.order_number_seq') AS \"Value\"")
            .SingleAsync(ct);
        return number.ToString(CultureInfo.InvariantCulture);
    }

    public async Task<Guid> AddAsync(OrderPlacement placement, CancellationToken ct)
    {
        var order = Order.Place(placement);
        await db.Orders.AddAsync(order, ct);
        return order.Id;
    }

    public async Task SaveAsync(CancellationToken ct)
    {
        await db.SaveChangesAsync(ct);
        if (db.Database.CurrentTransaction is { } transaction)
        {
            await transaction.CommitAsync(ct);
        }
    }
}
