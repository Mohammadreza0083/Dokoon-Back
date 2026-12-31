using System.Text.Json.Serialization;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Contracts;

public record RestaurantCardDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Sub { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CoverUrl { get; init; }
    public double Rating { get; init; }
    public int Reviews { get; init; }
    public int EtaMin { get; init; }
    public int EtaMax { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public long? Fee { get; init; }
    public long MinOrder { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? DistanceKm { get; init; }
    public bool Open { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public DateTimeOffset? OpensNext { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public RestaurantBadgeDto? Badge { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Offer { get; init; }
    public bool IsFavorite { get; init; }

    /// <summary>RESTAURANT or LOGHMECHI; null means nobody delivers right now, so only pickup is possible.</summary>
    public string? DeliveryProvider { get; init; }

    /// <summary>False without a provider, or when the known customer point is out of its range.</summary>
    public bool DeliveryAvailable { get; init; }
    public bool PickupAvailable { get; init; }
}

public sealed record RestaurantBadgeDto(string Text, string Tone);

public interface IRestaurantCards
{
    Task<IReadOnlyDictionary<Guid, RestaurantCardDto>> CardsAsync(IReadOnlyCollection<Guid> ids, GeoPoint? point, Guid? customerId, CancellationToken ct);
}
