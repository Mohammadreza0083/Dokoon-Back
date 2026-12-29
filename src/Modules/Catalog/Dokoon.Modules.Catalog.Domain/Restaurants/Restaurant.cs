using Dokoon.SharedKernel;
using Dokoon.SharedKernel.Text;

namespace Dokoon.Modules.Catalog.Domain.Restaurants;

public enum RestaurantStatus
{
    /// <summary>Registered, not approved yet (E5). Panel only; customers never see it.</summary>
    Pending,

    Active,

    /// <summary>Stopped by an admin (B-52). Panel only; customers never see it.</summary>
    Suspended,
}

/// <summary>What the manager may edit on the profile (PATCH /r/me), and what a seed sets.</summary>
public sealed record RestaurantDetails(string Name, string? Sub, string AddressText, GeoPoint Location, string? Phone);

/// <summary>
/// A restaurant (B-22). Its manager is the Identity user that signs in to /r; authorization always
/// uses <see cref="ManagerUserId"/>, never an id sent by a client.
/// </summary>
public sealed class Restaurant : AggregateRoot<Guid>
{
    public const int NameMinLength = 2;
    public const int NameMaxLength = 80;
    public const int SubMaxLength = 80;
    public const int AddressMinLength = 8;
    public const int AddressMaxLength = 300;
    public const int EtaLowerBound = 5;
    public const int EtaUpperBound = 120;
    public const decimal DefaultCommissionPercent = 12m;
    public const int MaxTags = 10;

    private readonly List<RestaurantCuisine> _cuisines = [];
    private string[] _tags = [];

    private Restaurant() { }

    public Guid ManagerUserId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary><see cref="PersianText.Normalize"/> of name and sub, for search.</summary>
    public string SearchText { get; private set; } = string.Empty;

    public string? Sub { get; private set; }
    public string AddressText { get; private set; } = string.Empty;
    public double Lat { get; private set; }
    public double Lng { get; private set; }
    public Guid CityId { get; private set; }
    public string? Phone { get; private set; }
    public RestaurantStatus Status { get; private set; }

    /// <summary>The manual switch of PUT /r/open; weekly hours are separate.</summary>
    public bool IsOpenSwitch { get; private set; }
    public DateTimeOffset? ForcedClosedUntil { get; private set; }

    public bool AllowCash { get; private set; }
    public bool AllowExtras { get; private set; }

    // TDD skeleton (E7)
    public string DefaultCourier { get; private set; } = "loghmechi";
    public bool FallbackToLoghmechi { get; private set; } = true;
    public long? OwnCourierFee { get; private set; }
    public double? OwnCourierRadiusKm { get; private set; }
    public DateTimeOffset? OwnCourierUnavailableUntil { get; private set; }
    public int EtaMin { get; private set; }
    public int EtaMax { get; private set; }

    /// <summary>Toman; set by an admin (owner decision 3), default from settings.</summary>
    public long DeliveryFee { get; private set; }

    public long MinOrder { get; private set; }

    /// <summary>The creation-time rate. New orders use <see cref="CommissionRateFor"/>, which follows the saved default.</summary>
    public decimal CommissionPercent { get; private set; }
    public decimal? CommissionRateOverride { get; private set; }
    public long? DebtCapOverride { get; private set; }
    public double Rating { get; private set; }
    public int ReviewCount { get; private set; }
    public Guid? CoverUploadId { get; private set; }
    public string? CoverUrl { get; private set; }
    public IReadOnlyList<Guid> CuisineIds => _cuisines.Select(x => x.CuisineId).ToArray();
    public IReadOnlyCollection<RestaurantCuisine> Cuisines => _cuisines.AsReadOnly();
    public IReadOnlyList<string> Tags => Array.AsReadOnly(_tags);
    public WeeklySchedule Schedule { get; private set; } = WeeklySchedule.AlwaysClosed;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    public GeoPoint Location => GeoPoint.Create(Lat, Lng).Value;

    /// <summary>Active and not deleted.</summary>
    public bool IsVisibleToCustomers => Status == RestaurantStatus.Active && DeletedAt is null;

    /// <summary>
    /// A new restaurant: Pending, switch on, every day closed, eta 30..45, cash and extras allowed,
    /// commission 12. <c>NAME_INVALID</c> / <c>ADDRESS_INVALID</c> for texts out of range (after trim).
    /// </summary>
    public static Result<Restaurant> Create(Guid managerUserId, RestaurantDetails details, Guid cityId, long deliveryFee, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        var sub = details.Sub?.Trim();
        if (sub?.Length > SubMaxLength)
        {
            return CatalogErrors.NameInvalid;
        }

        if (managerUserId == Guid.Empty || cityId == Guid.Empty || deliveryFee < 0 || details.Phone?.Length > 32)
        {
            return CommonErrors.BadRequest;
        }

        var restaurant = new Restaurant
        {
            Id = Ids.New(),
            ManagerUserId = managerUserId,
            Sub = sub,
            Phone = details.Phone?.Trim(),
            CreatedAt = now,
            Status = RestaurantStatus.Pending,
            IsOpenSwitch = true,
            AllowCash = true,
            AllowExtras = true,
            EtaMin = 30,
            EtaMax = 45,
            DeliveryFee = deliveryFee,
            CommissionPercent = DefaultCommissionPercent,
        };
        var edited = restaurant.UpdateProfile(details.Name, details.AddressText, details.Location, cityId);
        return edited.IsSuccess ? restaurant : edited.Error;
    }

    public void Activate() => Status = RestaurantStatus.Active;

    public void Suspend() => Status = RestaurantStatus.Suspended;

    /// <summary>Soft delete; idempotent.</summary>
    public void Delete(DateTimeOffset now) => DeletedAt ??= now;

    /// <summary>PATCH /r/me: a null location keeps the current one (and its city).</summary>
    public Result UpdateProfile(string name, string addressText, GeoPoint? location, Guid? cityId)
    {
        var cleanName = name?.Trim();
        if (cleanName is not { Length: >= NameMinLength and <= NameMaxLength })
        {
            return CatalogErrors.NameInvalid;
        }

        var cleanAddress = addressText?.Trim();
        if (cleanAddress is not { Length: >= AddressMinLength and <= AddressMaxLength })
        {
            return CatalogErrors.AddressInvalid;
        }

        if ((location is null) != (cityId is null) || cityId == Guid.Empty)
        {
            return CommonErrors.BadRequest;
        }

        Name = cleanName;
        SearchText = PersianText.Normalize($"{Name} {Sub}");
        AddressText = cleanAddress;
        if (location is not null)
        {
            Lat = location.Lat;
            Lng = location.Lng;
            CityId = cityId!.Value;
        }

        return Result.Success();
    }

    public void SetOpenSwitch(bool open) => IsOpenSwitch = open;

    public Result ForceClose(DateTimeOffset until, DateTimeOffset now)
    {
        if (until <= now)
        {
            return CommonErrors.BadRequest;
        }

        ForcedClosedUntil = until.ToUniversalTime();
        return Result.Success();
    }

    public void SetSchedule(WeeklySchedule schedule) => Schedule = schedule ?? throw new ArgumentNullException(nameof(schedule));

    /// <returns><c>ETA_INVALID</c> unless 5 &lt;= etaMin &lt;= etaMax &lt;= 120; a bad courier is a bad request.</returns>
    public Result UpdateSettings(bool allowCash, bool allowExtras, int etaMin, int etaMax, string? defaultCourier = null,
        bool? fallbackToLoghmechi = null, long? ownCourierFee = null, double? ownCourierRadiusKm = null)
    {
        if (etaMin < EtaLowerBound || etaMax > EtaUpperBound || etaMin > etaMax)
        {
            return CatalogErrors.EtaInvalid;
        }

        if (defaultCourier is not null && defaultCourier is not ("loghmechi" or "own"))
        {
            return CommonErrors.BadRequest;
        }

        if (ownCourierFee is < 0 || ownCourierRadiusKm is { } radius && (!double.IsFinite(radius) || radius <= 0))
        {
            return CatalogErrors.OwnCourierSettingsInvalid;
        }

        (AllowCash, AllowExtras, EtaMin, EtaMax) = (allowCash, allowExtras, etaMin, etaMax);
        if (defaultCourier is not null)
        {
            DefaultCourier = defaultCourier;
        }

        if (DefaultCourier == "own")
        {
            FallbackToLoghmechi = fallbackToLoghmechi ?? FallbackToLoghmechi;
            OwnCourierFee = ownCourierFee ?? OwnCourierFee;
            OwnCourierRadiusKm = ownCourierRadiusKm ?? OwnCourierRadiusKm;
        }
        else
        {
            OwnCourierUnavailableUntil = null;
        }

        return Result.Success();
    }

    public Result SetOwnCourierAvailability(bool available, DateTimeOffset now)
    {
        if (DefaultCourier != "own")
        {
            return CatalogErrors.CourierAvailabilityInvalid;
        }

        var until = available ? (DateTimeOffset?)null : CatalogTime.NextMidnight(now);
        if (OwnCourierUnavailableUntil != until)
        {
            OwnCourierUnavailableUntil = until;
            Raise(new OwnCourierAvailabilityChanged(Ids.New(), now, Id, ManagerUserId, available, until, FallbackToLoghmechi));
        }

        return Result.Success();
    }

    public DateTimeOffset? OwnCourierUnavailableUntilAt(DateTimeOffset now)
        => DefaultCourier == "own" && OwnCourierUnavailableUntil > now ? OwnCourierUnavailableUntil : null;

    public string? EffectiveCourierAt(DateTimeOffset now)
        => OwnCourierUnavailableUntilAt(now) is null ? DefaultCourier : FallbackToLoghmechi ? "loghmechi" : null;

    public void SetCuisines(IEnumerable<Guid> cuisineIds)
    {
        ArgumentNullException.ThrowIfNull(cuisineIds);
        var ids = cuisineIds.ToHashSet();
        _cuisines.RemoveAll(c => !ids.Contains(c.CuisineId));
        var current = _cuisines.Select(c => c.CuisineId).ToHashSet();
        _cuisines.AddRange(ids.Except(current).Select(c => new RestaurantCuisine(Id, c)));
    }

    /// <summary>Lower-case ASCII slugs, distinct, at most <see cref="MaxTags"/>.</summary>
    public Result SetTags(IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        var normalized = tags.Select(tag => tag.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToArray();
        if (normalized.Length > MaxTags || normalized.Any(tag => tag.Length is < 1 or > 40
            || tag.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')))
        {
            return CommonErrors.BadRequest;
        }

        _tags = normalized;
        return Result.Success();
    }

    /// <summary>Admin values (B-52); a negative fee or min order is refused.</summary>
    public Result SetCommercialTerms(long deliveryFee, long minOrder)
    {
        if (deliveryFee < 0 || minOrder < 0)
        {
            return CatalogErrors.PriceInvalid;
        }

        (DeliveryFee, MinOrder) = (deliveryFee, minOrder);
        return Result.Success();
    }

    /// <summary>The restaurant's own rate, or the platform default when it has none.</summary>
    public decimal CommissionRateFor(decimal platformDefault) => CommissionRateOverride ?? platformDefault;

    public Result SetFinanceOverrides(decimal? commissionRate, long? debtCap)
    {
        if (commissionRate is { } rate && (rate is < 0 or > 100 || decimal.Round(rate, 1) != rate)
            || debtCap < 0)
        {
            return CommonErrors.BadRequest;
        }

        CommissionRateOverride = commissionRate;
        DebtCapOverride = debtCap;
        CommissionPercent = commissionRate ?? DefaultCommissionPercent;
        return Result.Success();
    }

    /// <summary>Kept by the reviews module (E9).</summary>
    // TDD skeleton (E6)
    public void AddRating(int stars)
    {
        if (stars is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(stars));
        }

        Rating = (Rating * ReviewCount + stars) / (ReviewCount + 1);
        ReviewCount++;
    }

    public void SetRating(double rating, int reviewCount)
    {
        if (!double.IsFinite(rating) || rating is < 0 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(rating));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(reviewCount);
        (Rating, ReviewCount) = (rating, reviewCount);
    }

    public void SetCover(Guid uploadId, string publicUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(publicUrl);
        (CoverUploadId, CoverUrl) = (uploadId, publicUrl);
    }

    /// <summary>Visible, switch on, and inside the weekly hours (Tehran time).</summary>
    public bool IsOpenAt(DateTimeOffset utc) => IsVisibleToCustomers && IsOpenSwitch
        && (ForcedClosedUntil is null || ForcedClosedUntil <= utc) && Schedule.IsOpenAt(utc, CatalogTime.Tehran);

    /// <summary>Null while open, for a hidden restaurant, or when no day is open.</summary>
    public DateTimeOffset? OpensNextAfter(DateTimeOffset utc)
    {
        if (!IsVisibleToCustomers || !IsOpenSwitch || IsOpenAt(utc))
        {
            return null;
        }

        if (ForcedClosedUntil is { } until && until > utc)
        {
            return Schedule.IsOpenAt(until, CatalogTime.Tehran) ? until : Schedule.NextOpeningAfter(until, CatalogTime.Tehran);
        }

        return Schedule.NextOpeningAfter(utc, CatalogTime.Tehran);
    }
}

/// <summary>One cuisine classification of a restaurant.</summary>
public sealed record RestaurantCuisine(Guid RestaurantId, Guid CuisineId);
