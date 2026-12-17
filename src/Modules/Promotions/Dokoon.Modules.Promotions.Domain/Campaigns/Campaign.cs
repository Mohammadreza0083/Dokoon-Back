using System.Linq.Expressions;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Domain.Campaigns;

public sealed class Campaign : AggregateRoot<Guid>
{
    public string Title { get; private set; } = string.Empty;
    public string Text { get; private set; } = string.Empty;
    public string ImageUrl { get; private set; } = string.Empty;
    public Guid[] RestaurantIds { get; private set; } = [];
    public Guid[] CityIds { get; private set; } = [];
    public DateTimeOffset StartsAt { get; private set; }
    public DateTimeOffset EndsAt { get; private set; }
    public bool ShowOnHome { get; private set; }
    public int Priority { get; private set; }
    public string? BadgeText { get; private set; }
    public string? BadgeTone { get; private set; }

    public static Expression<Func<Campaign, bool>> ActiveAt(DateTimeOffset now)
        => campaign => campaign.StartsAt <= now && now < campaign.EndsAt;
}
