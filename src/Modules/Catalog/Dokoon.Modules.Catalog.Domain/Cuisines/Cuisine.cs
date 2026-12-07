using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Domain.Cuisines;

/// <summary>
/// A food category of the home screen and the <c>category</c> filter (pizza, kebab...). A small list an
/// admin curates; the title is data (Persian), never code.
/// </summary>
public sealed class Cuisine : AggregateRoot<Guid>
{
    private Cuisine() { }

    public string Slug { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string? ImageUrl { get; private set; }
    public int Sort { get; private set; }
    public bool IsActive { get; private set; }

    public static Cuisine Create(string slug, string title, int sort, string? imageUrl = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(slug);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slug.Trim().Length, 64);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(title.Trim().Length, 80);
        return new Cuisine
        {
            Id = Ids.New(),
            Slug = slug.Trim().ToLowerInvariant(),
            Title = title.Trim(),
            ImageUrl = imageUrl,
            Sort = sort,
            IsActive = true,
        };
    }

    public void Deactivate() => IsActive = false;
}
