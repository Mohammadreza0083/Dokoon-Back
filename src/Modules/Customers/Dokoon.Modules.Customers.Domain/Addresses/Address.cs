using Dokoon.SharedKernel;

namespace Dokoon.Modules.Customers.Domain.Addresses;

/// <summary>What the customer typed; already validated for shape by the command validator.</summary>
public sealed record AddressDetails(
    string Title, string FullText, string? Plaque, string? Unit, GeoPoint Location, string RecipientName, PhoneNumber RecipientPhone);

/// <summary>
/// A delivery address of a customer (B-20). Soft-deleted, because old orders keep their own snapshot and
/// the row is still useful for support. <see cref="CityId"/> is the serving city at the time of saving.
/// </summary>
public sealed class Address : AggregateRoot<Guid>
{
    public const int MaxPerCustomer = 20;
    public const int TitleMaxLength = 40;
    public const int FullTextMaxLength = 300;
    public const int PlaqueMaxLength = 20;
    public const int UnitMaxLength = 20;
    public const int RecipientNameMaxLength = 60;

    private Address() { }

    public Guid UserId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string FullText { get; private set; } = string.Empty;
    public string? Plaque { get; private set; }
    public string? Unit { get; private set; }

    /// <summary>Stored as two columns; see <see cref="Location"/>.</summary>
    public double Lat { get; private set; }

    public double Lng { get; private set; }
    public string RecipientName { get; private set; } = string.Empty;

    /// <summary>Canonical 09xxxxxxxxx.</summary>
    public string RecipientPhone { get; private set; } = string.Empty;

    public Guid CityId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? DeletedAt { get; private set; }

    public GeoPoint Location => GeoPoint.Create(Lat, Lng).Value;
    public bool IsDeleted => DeletedAt is not null;

    /// <summary>Texts are trimmed; empty optional texts become null.</summary>
    public static Address Create(Guid userId, AddressDetails details, Guid cityId, DateTimeOffset now)
    {
        var address = new Address { Id = Ids.New(), UserId = userId, CreatedAt = now };
        address.Update(details, cityId, now);
        return address;
    }

    /// <summary>Replaces every field (PATCH sends the whole AddressInput, as the contract says).</summary>
    public void Update(AddressDetails details, Guid cityId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(details);
        Title = details.Title.Trim();
        FullText = details.FullText.Trim();
        Plaque = TrimOptional(details.Plaque);
        Unit = TrimOptional(details.Unit);
        Lat = details.Location.Lat;
        Lng = details.Location.Lng;
        RecipientName = details.RecipientName.Trim();
        RecipientPhone = details.RecipientPhone.Value;
        CityId = cityId;
        UpdatedAt = now;
    }

    private static string? TrimOptional(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>Idempotent: keeps the first time.</summary>
    public void Delete(DateTimeOffset now) => DeletedAt ??= now;
}
