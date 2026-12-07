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

    private OptionGroup(Guid id, string title, bool required, int max, OptionItem[] options)
    {
        Id = id;
        Title = title;
        Required = required;
        Max = max;
        Options = Array.AsReadOnly(options);
    }

    public Guid Id { get; }
    public string Title { get; }
    public bool Required { get; }

    /// <summary>1..8, and never more than the number of options.</summary>
    public int Max { get; }

    public IReadOnlyList<OptionItem> Options { get; }

    /// <summary>Customer contract: 1 for a required group, else 0.</summary>
    public int Min => Required ? 1 : 0;

    /// <summary>A paid add-on group: some option has a price. Hidden from customers when allowExtras is false.</summary>
    public bool IsExtra => Options.Any(option => option.Price > 0);

    public static OptionGroup Restore(Guid id, string title, bool required, int max, IEnumerable<OptionItem> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new OptionGroup(id, title, required, max, options.ToArray());
    }

    /// <summary>
    /// <c>OPTION_GROUP_INVALID</c> for a bad title, 0 or more than 20 options, an option name empty or
    /// over 40, a negative price, or Max outside 1..min(8, options). Ids in <paramref name="keepIds"/> are
    /// kept; any other id is replaced by a new one.
    /// </summary>
    public static Result<OptionGroup> Create(OptionGroupInput input, IReadOnlySet<Guid> keepIds)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(keepIds);
        var title = input.Title?.Trim();
        if (title is not { Length: > 0 and <= TitleMaxLength } || input.Options is not { Count: > 0 and <= MaxOptions }
            || input.Max < 1 || input.Max > Math.Min(input.Options.Count, MaxChoices))
        {
            return CatalogErrors.OptionGroupInvalid;
        }

        var unused = keepIds.ToHashSet();
        Guid IdOf(Guid? id) => id is { } known && unused.Remove(known) ? known : Ids.New();

        var groupId = IdOf(input.Id);
        var options = new OptionItem[input.Options.Count];
        for (var index = 0; index < options.Length; index++)
        {
            var option = input.Options[index];
            var name = option?.Name?.Trim();
            if (option is null || name is not { Length: > 0 and <= TitleMaxLength } || option.Price < 0)
            {
                return CatalogErrors.OptionGroupInvalid;
            }

            options[index] = new OptionItem(IdOf(option.Id), name, option.Price);
        }

        return new OptionGroup(groupId, title, input.Required, input.Max, options);
    }
}
