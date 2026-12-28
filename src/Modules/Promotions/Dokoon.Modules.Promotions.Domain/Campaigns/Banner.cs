using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Domain.Campaigns;

public sealed record BannerDetails(string Title, string Kind, Guid CityId, string CityName, string ImageUrl,
    DateOnly StartDay, DateOnly EndDay, string DestinationKind, string? DestinationId, string? DestinationName);

public sealed class Banner : AggregateRoot<Guid>
{
    private Banner() { }

    public string Title { get; private set; } = string.Empty;
    public string Kind { get; private set; } = string.Empty;
    public Guid CityId { get; private set; }
    public string CityName { get; private set; } = string.Empty;
    public string ImageUrl { get; private set; } = string.Empty;
    public DateOnly StartDay { get; private set; }
    public DateOnly EndDay { get; private set; }
    public string DestinationKind { get; private set; } = string.Empty;
    public string? DestinationId { get; private set; }
    public string? DestinationName { get; private set; }
    public bool Enabled { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static Banner Create(BannerDetails details, DateTimeOffset now)
    {
        var banner = new Banner { Id = Ids.New(), CreatedAt = now, Enabled = true };
        banner.Update(details);
        return banner;
    }

    public void Update(BannerDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        Title = details.Title;
        Kind = details.Kind;
        CityId = details.CityId;
        CityName = details.CityName;
        ImageUrl = details.ImageUrl;
        StartDay = details.StartDay;
        EndDay = details.EndDay;
        DestinationKind = details.DestinationKind;
        DestinationId = details.DestinationId;
        DestinationName = details.DestinationName;
    }

    public Result SetEnabled(bool enabled, DateOnly today)
    {
        if (enabled && EndDay < today)
        {
            return new Error("BANNER_ENDED", "An ended banner cannot be enabled.", ErrorKind.Conflict);
        }

        Enabled = enabled;
        return Result.Success();
    }
}
