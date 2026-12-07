// TDD skeleton (E4): signatures only; RestaurantTests define the behavior.
using Dokoon.SharedKernel;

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

    private Restaurant() { }

    public Guid ManagerUserId { get; private set; }
    public string Name { get; private set; } = string.Empty;

    /// <summary><see cref="Text.PersianText.Normalize"/> of name and sub, for search.</summary>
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

    public bool AllowCash { get; private set; }
    public bool AllowExtras { get; private set; }
    public int EtaMin { get; private set; }
    public int EtaMax { get; private set; }

    /// <summary>Toman; set by an admin (owner decision 3), default from settings.</summary>
    public long DeliveryFee { get; private set; }

    public long MinOrder { get; private set; }
    public decimal CommissionPercent { get; private set; }
    public double Rating { get; private set; }
    public int ReviewCount { get; private set; }
    public Guid? CoverUploadId { get; private set; }
    public string? CoverUrl { get; private set; }
    public IReadOnlyList<Guid> CuisineIds => throw new NotImplementedException();
    public IReadOnlyList<string> Tags => throw new NotImplementedException();
    public WeeklySchedule Schedule => throw new NotImplementedException();
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    public GeoPoint Location => GeoPoint.Create(Lat, Lng).Value;

    /// <summary>Active and not deleted.</summary>
    public bool IsVisibleToCustomers => throw new NotImplementedException();

    /// <summary>
    /// A new restaurant: Pending, switch on, every day closed, eta 30..45, cash and extras allowed,
    /// commission 12. <c>NAME_INVALID</c> / <c>ADDRESS_INVALID</c> for texts out of range (after trim).
    /// </summary>
    public static Result<Restaurant> Create(Guid managerUserId, RestaurantDetails details, Guid cityId, long deliveryFee, DateTimeOffset now)
        => throw new NotImplementedException();

    public void Activate() => throw new NotImplementedException();

    public void Suspend() => throw new NotImplementedException();

    /// <summary>Soft delete; idempotent.</summary>
    public void Delete(DateTimeOffset now) => throw new NotImplementedException();

    /// <summary>PATCH /r/me: a null location keeps the current one (and its city).</summary>
    public Result UpdateProfile(string name, string addressText, GeoPoint? location, Guid? cityId) => throw new NotImplementedException();

    public void SetOpenSwitch(bool open) => throw new NotImplementedException();

    public void SetSchedule(WeeklySchedule schedule) => throw new NotImplementedException();

    /// <returns><c>ETA_INVALID</c> unless 5 &lt;= etaMin &lt;= etaMax &lt;= 120.</returns>
    public Result UpdateSettings(bool allowCash, bool allowExtras, int etaMin, int etaMax) => throw new NotImplementedException();

    public void SetCuisines(IEnumerable<Guid> cuisineIds) => throw new NotImplementedException();

    /// <summary>Lower-case ASCII slugs, distinct, at most <see cref="MaxTags"/>.</summary>
    public Result SetTags(IEnumerable<string> tags) => throw new NotImplementedException();

    /// <summary>Admin values (B-52); a negative fee or min order is refused.</summary>
    public Result SetCommercialTerms(long deliveryFee, long minOrder) => throw new NotImplementedException();

    /// <summary>Kept by the reviews module (E9).</summary>
    public void SetRating(double rating, int reviewCount) => throw new NotImplementedException();

    public void SetCover(Guid uploadId, string publicUrl) => throw new NotImplementedException();

    /// <summary>Visible, switch on, and inside the weekly hours (Tehran time).</summary>
    public bool IsOpenAt(DateTimeOffset utc) => throw new NotImplementedException();

    /// <summary>Null while open, for a hidden restaurant, or when no day is open.</summary>
    public DateTimeOffset? OpensNextAfter(DateTimeOffset utc) => throw new NotImplementedException();
}
