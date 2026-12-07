// TDD skeleton (E4): signatures only.
namespace Dokoon.Modules.Catalog.Domain.Cuisines;

/// <summary>
/// A food category of the home screen and the <c>category</c> filter (pizza, kebab...). A small list an
/// admin curates; the title is data (Persian), never code.
/// </summary>
public sealed class Cuisine : Dokoon.SharedKernel.AggregateRoot<Guid>
{
    private Cuisine() { }

    public string Slug { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string? ImageUrl { get; private set; }
    public int Sort { get; private set; }
    public bool IsActive { get; private set; }

    public static Cuisine Create(string slug, string title, int sort, string? imageUrl = null) => throw new NotImplementedException();

    public void Deactivate() => throw new NotImplementedException();
}
