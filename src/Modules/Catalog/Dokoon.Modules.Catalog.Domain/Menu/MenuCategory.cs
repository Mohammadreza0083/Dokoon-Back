using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Domain.Menu;

/// <summary>A section of one restaurant's menu (B-24).</summary>
public sealed class MenuCategory : AggregateRoot<Guid>
{
    public const int LabelMaxLength = 40;
    public const int MaxPerRestaurant = 50;

    private MenuCategory() { }

    public Guid RestaurantId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public int Sort { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <returns><c>NAME_INVALID</c> for a label empty after trim or longer than 40.</returns>
    public static Result<MenuCategory> Create(Guid restaurantId, string label, int sort, DateTimeOffset now)
    {
        var category = new MenuCategory { Id = Ids.New(), RestaurantId = restaurantId, Sort = sort, CreatedAt = now };
        var renamed = category.Rename(label);
        return renamed.IsSuccess ? category : renamed.Error;
    }

    public Result Rename(string label)
    {
        var trimmed = label?.Trim();
        if (trimmed is not { Length: > 0 and <= LabelMaxLength })
        {
            return CatalogErrors.NameInvalid;
        }

        Label = trimmed;
        return Result.Success();
    }
}
