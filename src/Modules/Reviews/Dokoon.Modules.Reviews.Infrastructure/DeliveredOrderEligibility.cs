using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Reviews.Application.Abstractions;
using Dokoon.Modules.Reviews.Domain;
using Dokoon.SharedKernel;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Reviews.Infrastructure;

public sealed class DeliveredOrderEligibility(ICustomerFoodHistory orders, IOptions<ReviewsOptions> options, TimeProvider clock)
    : IReviewEligibility
{
    public async Task<Result> CheckAsync(Guid userId, Guid foodId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var deliveredAt = await orders.LastDeliveredWithFoodAsync(userId, foodId, ct);
        return deliveredAt >= now.AddDays(-options.Value.EligibilityDays) && deliveredAt <= now
            ? Result.Success()
            : ReviewErrors.NotAllowed;
    }
}
