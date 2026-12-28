using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Dispatch.Infrastructure.Persistence;

public sealed class NoCourierChoiceLedger(DispatchDbContext db, DeliveryJobStore jobs, ICourierNotifier notifier, TimeProvider clock)
    : INoCourierChoiceLedger
{
    public async Task<Result<NoCourierChoiceDecision>> ClaimAsync(Guid orderId, string choice, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var job = await jobs.LockByOrderIdAsync(orderId, ct);
        if (job is null)
        {
            return new Error("INVALID_TRANSITION", "The order has no failed courier search.", ErrorKind.Conflict);
        }

        var pending = job.Offers.Where(offer => offer.Status == OfferStatus.Pending).ToArray();
        var claim = job.SelectNoCourierChoice(choice, clock.GetUtcNow());
        if (claim.IsFailure)
        {
            return claim.Error;
        }

        await jobs.SaveAsync(ct);
        await transaction.CommitAsync(ct);
        if (claim.Value.Choice != "WAIT")
        {
            foreach (var offer in pending)
            {
                await notifier.OfferRevokedAsync(offer.CourierUserId, offer.Id, "canceled", ct);
            }
        }

        return claim;
    }
}
