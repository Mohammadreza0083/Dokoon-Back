using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Inbox;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Payments.Application.Payments;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Payments;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Modules.Payments.Infrastructure;

public static class AdminPaymentActionServices
{
    public static IServiceCollection AddAdminPaymentActions(this IServiceCollection services)
    {
        services.AddScoped<AdminPaymentPresenter>();
        services.AddScoped<IAdminPaymentActionStore, AdminPaymentActionStore>();
        services.AddScoped<ICashRefunds, UnavailableCashRefunds>();
        services.AddScoped<InboxGuard<PaymentsDbContext>>();
        services.AddScoped<IIntegrationEventConsumer<AdminPaymentActionRecorded>, AdminPaymentActionAudit>();
        return services;
    }
}

public sealed class AdminPaymentActionStore(PaymentsDbContext db) : IAdminPaymentActionStore
{
    public Task LockRequestAsync(Guid actorUserId, Guid requestKey, CancellationToken ct)
    {
        var key = $"payments-admin-action:{actorUserId}:{requestKey}";
        return db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
    }

    public Task<AdminPaymentAction?> FindAsync(Guid actorUserId, Guid requestKey, CancellationToken ct)
        => db.AdminPaymentActions.AsNoTracking()
            .SingleOrDefaultAsync(action => action.ActorUserId == actorUserId && action.RequestKey == requestKey, ct);

    public async Task<IReadOnlyList<Guid>> SucceededPaymentsAsync(Guid orderId, CancellationToken ct)
        => await db.Payments.Where(payment => payment.OrderId == orderId && payment.Status == PaymentStatus.Succeeded)
            .Select(payment => payment.Id).Take(2).ToArrayAsync(ct);

    public async Task<Payment?> LockPaymentAsync(Guid paymentId, CancellationToken ct)
        => (await db.Payments.FromSql($"SELECT * FROM payments.payments WHERE id = {paymentId} FOR UPDATE")
            .AsNoTracking().ToListAsync(ct)).SingleOrDefault();

    public async Task<(long Reserved, long WithoutPickupFee)> ReservedAsync(Guid paymentId, CancellationToken ct)
    {
        var open = db.Refunds.Where(refund => refund.PaymentId == paymentId && refund.Status != RefundStatus.Failed);
        return (await open.SumAsync(refund => refund.AmountToman, ct),
            await open.Where(refund => refund.Reason != Refund.PickupReason).SumAsync(refund => refund.AmountToman, ct));
    }

    public void Add(Refund refund) => db.Refunds.Add(refund);

    public void Add(AdminPaymentAction action) => db.AdminPaymentActions.Add(action);

    public Task FlushAsync(CancellationToken ct) => db.SaveChangesAsync(ct);
}

/// <summary>Open until Promotions offers a contract that issues customer-bound single-use codes (D-218).</summary>
public sealed class UnavailableCashRefunds : ICashRefunds
{
    public Task<Result<AdminRefundResult>> RefundAsync(CashRefundRequest request, CancellationToken ct)
        => Task.FromResult(Result<AdminRefundResult>.Failure(PaymentActionErrors.NotRefundable));
}

/// <summary>Copies a committed action to the admin activity log once per event.</summary>
public sealed class AdminPaymentActionAudit(PaymentsDbContext db, InboxGuard<PaymentsDbContext> inbox, IAdminAuditLog audit)
    : IIntegrationEventConsumer<AdminPaymentActionRecorded>
{
    public async Task HandleAsync(AdminPaymentActionRecorded integrationEvent, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!await inbox.TryMarkProcessedAsync(integrationEvent.EventId, nameof(AdminPaymentActionAudit), ct))
        {
            return;
        }

        await audit.WriteAsync(integrationEvent.ActorUserId, integrationEvent.Action, integrationEvent.PaymentId.ToString(), ct);
        await transaction.CommitAsync(ct);
    }
}
