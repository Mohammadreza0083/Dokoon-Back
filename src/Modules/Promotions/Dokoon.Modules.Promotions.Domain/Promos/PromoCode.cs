using Dokoon.Modules.Promotions.Contracts;
using Dokoon.SharedKernel;
using Dokoon.SharedKernel.Text;

namespace Dokoon.Modules.Promotions.Domain.Promos;

public sealed class PromoCode : AggregateRoot<Guid>
{
    public string Code { get; private set; } = string.Empty;
    public string Kind { get; private set; } = string.Empty;
    public long Value { get; private set; }
    public long? MaxDiscount { get; private set; }
    public long MinItemsTotal { get; private set; }
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public int? TotalLimit { get; private set; }
    public int PerUserLimit { get; private set; } = 1;
    public bool FirstOrderOnly { get; private set; }
    public Guid[] RestaurantIds { get; private set; } = [];
    public Guid[] CityIds { get; private set; } = [];
    public string Visibility { get; private set; } = "hidden";
    public string Title { get; private set; } = string.Empty;
    public string Sub { get; private set; } = string.Empty;
    public string Badge { get; private set; } = string.Empty;
    public string FundedBy { get; private set; } = "platform";
    public bool Active { get; private set; }

    public const int MaxInputLength = 64;

    public static Result<PromoCode> CreateCampaign(string code, string kind, long value, long? cap, long? minimum,
        int usageLimit, int perUserLimit, DateTimeOffset startsAt, DateTimeOffset endsAt, Guid? cityId)
    {
        if (code.Length is < 4 or > 20 || !code.All(character => char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character))
            || kind is not ("fixed" or "percent") || value < 1 || kind == "percent" && value > 90
            || cap < 1 || minimum < 0 || endsAt <= startsAt || usageLimit is < 1 or > 1_000_000
            || perUserLimit is < 1 or > 1_000)
        {
            return CommonErrors.BadRequest;
        }

        return new PromoCode
        {
            Id = Ids.New(),
            Code = code,
            Kind = kind,
            Title = code,
            Value = value,
            MaxDiscount = cap,
            MinItemsTotal = minimum ?? 0,
            StartsAt = startsAt,
            EndsAt = endsAt,
            TotalLimit = usageLimit,
            PerUserLimit = perUserLimit,
            CityIds = cityId is { } city ? [city] : [],
            Active = true,
        };
    }

    public Result SetActive(bool active, DateTimeOffset now)
    {
        if (active && now >= EndsAt)
        {
            return PromoErrors.Expired;
        }

        Active = active;
        return Result.Success();
    }

    public static string NormalizeInput(string raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        return PersianText.NormalizeDigits(raw.Trim()).ToUpperInvariant();
    }

    public static bool HasValidFormat(string code)
        => code.Length is >= 3 and <= 20 && code.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '-');

    public Result<long> Evaluate(PromoContext context, int activeTotal, int activeForUser, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!Active) return PromoErrors.Invalid;
        if (now < StartsAt) return PromoErrors.NotStarted;
        if (now >= EndsAt) return PromoErrors.Expired;
        if ((RestaurantIds.Length > 0 && !RestaurantIds.Contains(context.RestaurantId))
            || (CityIds.Length > 0 && !CityIds.Contains(context.CityId))) return PromoErrors.NotApplicable;
        if (FirstOrderOnly && context.HasPriorOrder) return PromoErrors.FirstOrderOnly;
        if (context.ItemsTotal < MinItemsTotal) return PromoErrors.MinimumOrder;
        if (TotalLimit is { } limit && activeTotal >= limit) return PromoErrors.Exhausted;
        if (activeForUser >= PerUserLimit) return PromoErrors.UserLimit;
        return DiscountFor(context.ItemsTotal);
    }

    public long DiscountFor(long itemsTotal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(itemsTotal);
        return ComputeDiscount(Kind, Value, MaxDiscount, itemsTotal);
    }

    public static long ComputeDiscount(string kind, long value, long? cap, long itemsTotal)
    {
        if (kind == "fixed")
        {
            return Math.Min(Math.Clamp(value, 0, itemsTotal), Math.Max(0, cap ?? itemsTotal));
        }

        var percent = Math.Clamp(value, 0, 100);
        // Split before multiplication to avoid overflow even for long.MaxValue.
        var discount = (itemsTotal / 100 * percent) + (itemsTotal % 100 * percent / 100);
        return Math.Min(discount, Math.Max(0, cap ?? discount));
    }
}
