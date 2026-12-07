// TDD skeleton (E4): signatures only; FoodTests define the behavior.
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Catalog.Domain.Menu;

/// <summary>One choice inside a group. <paramref name="Price"/> is added to the food price (toman, >= 0).</summary>
public sealed record OptionItem(Guid Id, string Name, long Price, bool Available = true);

/// <summary>What the panel sends for one option; a null or foreign id gets a new server id.</summary>
public sealed record OptionItemInput(Guid? Id, string Name, long Price);

public sealed record OptionGroupInput(Guid? Id, string Title, bool Required, int Max, IReadOnlyList<OptionItemInput> Options);

/// <summary>A group of options of one food (size, extras...).</summary>
public sealed class OptionGroup
{
    public const int TitleMaxLength = 40;
    public const int MaxOptions = 20;
    public const int MaxChoices = 8;

    private OptionGroup() { }

    public Guid Id { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public bool Required { get; private set; }

    /// <summary>1..8, and never more than the number of options.</summary>
    public int Max { get; private set; }

    public IReadOnlyList<OptionItem> Options => throw new NotImplementedException();

    /// <summary>Customer contract: 1 for a required group, else 0.</summary>
    public int Min => throw new NotImplementedException();

    /// <summary>A paid add-on group: some option has a price. Hidden from customers when allowExtras is false.</summary>
    public bool IsExtra => throw new NotImplementedException();

    /// <summary>
    /// <c>OPTION_GROUP_INVALID</c> for a bad title, 0 or more than 20 options, an option name empty or
    /// over 40, a negative price, or Max outside 1..min(8, options). Ids in <paramref name="keepIds"/> are
    /// kept; any other id is replaced by a new one.
    /// </summary>
    public static Result<OptionGroup> Create(OptionGroupInput input, IReadOnlySet<Guid> keepIds) => throw new NotImplementedException();
}
