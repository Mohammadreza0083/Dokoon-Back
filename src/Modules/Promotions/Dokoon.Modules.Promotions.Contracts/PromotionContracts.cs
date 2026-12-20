using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Contracts;

public sealed record PromoContext(Guid CustomerUserId, Guid RestaurantId, Guid CityId, long ItemsTotal, bool HasPriorOrder,
    long? ExpectedDiscount = null);
public sealed record PromoEvaluation(string Status, string? Reason, long Discount, Guid? PromoId, string? NormalizedCode = null);

public interface IPromoEvaluator
{
    Task<PromoEvaluation> EvaluateAsync(string? code, PromoContext context, CancellationToken ct);
}

public interface IPromoReservations
{
    Task<Result<PromoEvaluation>> ReserveAsync(string code, Guid orderId, PromoContext context, CancellationToken ct);
}

public interface IPromoQuoteState
{
    Task<bool> TryRememberAsync(Guid customerId, Guid restaurantId, string code, long? discount, CancellationToken ct);
    Task<bool> HasDiscountChangedAsync(Guid customerId, Guid restaurantId, string code, long? discount, CancellationToken ct);
}

public sealed record CampaignBanner(Guid Id, string Title, string Text, string ImageUrl, IReadOnlyList<Guid> RestaurantIds);

public interface ICampaignBanners
{
    Task<IReadOnlyList<CampaignBanner>> ForHomeAsync(Guid? cityId, CancellationToken ct);
}

public sealed record RestaurantHighlight(Guid RestaurantId, string? BadgeText, string? BadgeTone, string? Offer);

public interface IRestaurantHighlights
{
    Task<IReadOnlyDictionary<Guid, RestaurantHighlight>> ForAsync(IReadOnlyCollection<Guid> restaurantIds, Guid? cityId, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, RestaurantHighlight>> ForRestaurantsAsync(IReadOnlyDictionary<Guid, Guid?> restaurantCities, CancellationToken ct);
}
