// TDD skeleton (E4): signatures only; FoodTests define the behavior.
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
    public static Result<MenuCategory> Create(Guid restaurantId, string label, int sort, DateTimeOffset now) => throw new NotImplementedException();

    public Result Rename(string label) => throw new NotImplementedException();
}
