using System.Text.Json;
using System.Text.Json.Serialization;
using Dokoon.Modules.Catalog.Domain;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Domain.Restaurants;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Catalog.Application.Panel;

public sealed record ManagedMenu(IReadOnlyList<MenuCategory> Categories, IReadOnlyList<Food> Foods);

public interface IManagedMenu
{
    Task<ManagedMenu> ReadAsync(Guid restaurantId, CancellationToken ct);
    Task LockAsync(Guid restaurantId, CancellationToken ct);
    Task<int> CategoryCountAsync(Guid restaurantId, CancellationToken ct);
    Task<int> LiveFoodCountAsync(Guid restaurantId, CancellationToken ct);
    Task<int> NextSortAsync(Guid restaurantId, CancellationToken ct);
    Task<bool> HasLiveFoodsAsync(Guid restaurantId, Guid categoryId, CancellationToken ct);
    Task<MenuCategory?> FindCategoryAsync(Guid restaurantId, Guid id, CancellationToken ct);
    Task<Food?> FindFoodAsync(Guid restaurantId, Guid id, CancellationToken ct);
    void Add(MenuCategory category);
    void Add(Food food);
    void Remove(MenuCategory category);
}

public sealed record CategoryInput(string? Label);
public sealed record MenuDiscountInput(long Price, string? Label, DateTimeOffset? EndsAt)
{
    internal DiscountInput ToDomain() => new(Price, Label == "festival" ? DiscountLabel.Festival : DiscountLabel.Special, EndsAt);
}

public sealed record MenuFoodInput(string? Name, string? Description, long? Price, Guid? CategoryId, string? Art,
    bool? Available, OptionGroupInput[]? Groups, MenuDiscountInput? Discount)
{
    internal FoodDetails ToDomain() => new(Name!, Description, Price!.Value, CategoryId!.Value, Art, Available ?? true);
}

public sealed record MenuFoodPatch(bool? Available, JsonElement Discount);
public sealed record PanelCategoryDto(Guid Id, string Label, int Sort);
public sealed record PanelDiscountDto(long Price, string Label, DateTimeOffset? EndsAt);
public sealed record PanelPhotoDto(string Status, string? Url, string? RejectReason);
public sealed record PanelOptionDto(Guid Id, string Name, long Price, bool Available);
public sealed record PanelGroupDto(Guid Id, string Title, bool Required, int Max, IReadOnlyList<PanelOptionDto> Options);
public sealed record PanelFoodDto(Guid Id, Guid CategoryId, string Name, string? Description, long Price, string? Art,
    bool Available, IReadOnlyList<PanelGroupDto> Groups,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PanelDiscountDto? Discount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PanelPhotoDto? Photo);
public sealed record PanelMenuDto(IReadOnlyList<PanelCategoryDto> Categories, IReadOnlyList<PanelFoodDto> Foods);

public sealed record GetPanelMenuQuery(Guid ManagerId) : IQuery<Result<PanelMenuDto>>;
public sealed record CreateCategoryCommand(Guid ManagerId, CategoryInput Input) : ICommand<Result<PanelCategoryDto>>;
public sealed record RenameCategoryCommand(Guid ManagerId, Guid Id, CategoryInput Input) : ICommand<Result<PanelCategoryDto>>;
public sealed record DeleteCategoryCommand(Guid ManagerId, Guid Id) : ICommand<Result>;
public sealed record CreateFoodCommand(Guid ManagerId, MenuFoodInput Input) : ICommand<Result<PanelFoodDto>>;
public sealed record UpdateFoodCommand(Guid ManagerId, Guid Id, MenuFoodInput Input) : ICommand<Result<PanelFoodDto>>;
public sealed record PatchFoodCommand(Guid ManagerId, Guid Id, MenuFoodPatch Input) : ICommand<Result<PanelFoodDto>>;
public sealed record DeleteFoodCommand(Guid ManagerId, Guid Id) : ICommand<Result>;

public sealed class GetPanelMenuValidator : AbstractValidator<GetPanelMenuQuery>
{
    public GetPanelMenuValidator() => RuleFor(q => q.ManagerId).NotEmpty();
}

public sealed class CategoryInputValidator : AbstractValidator<CategoryInput>
{
    public CategoryInputValidator() => RuleFor(b => b.Label).Must(label => label?.Trim().Length is > 0 and <= MenuCategory.LabelMaxLength);
}

public sealed class CreateCategoryValidator : AbstractValidator<CreateCategoryCommand>
{
    public CreateCategoryValidator()
    {
        RuleFor(c => c.ManagerId).NotEmpty();
        RuleFor(c => c.Input).SetValidator(new CategoryInputValidator());
    }
}

public sealed class RenameCategoryValidator : AbstractValidator<RenameCategoryCommand>
{
    public RenameCategoryValidator()
    {
        RuleFor(c => c.ManagerId).NotEmpty();
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Input).SetValidator(new CategoryInputValidator());
    }
}

public sealed class DeleteCategoryValidator : AbstractValidator<DeleteCategoryCommand>
{
    public DeleteCategoryValidator()
    {
        RuleFor(c => c.ManagerId).NotEmpty();
        RuleFor(c => c.Id).NotEmpty();
    }
}

public sealed class MenuFoodInputValidator : AbstractValidator<MenuFoodInput>
{
    public MenuFoodInputValidator()
    {
        RuleFor(c => c.Name).Must(name => name?.Trim().Length is >= Food.NameMinLength and <= Food.NameMaxLength);
        RuleFor(c => c.Description).MaximumLength(Food.DescriptionMaxLength);
        RuleFor(c => c.Art).MaximumLength(128);
        RuleFor(c => c.Price).Must(price => price is >= 1 and <= Food.MaxPrice);
        RuleFor(c => c.CategoryId).Must(id => id is { } category && category != Guid.Empty);
        RuleFor(c => c.Discount).Must(discount => discount is null || discount.Label is "special" or "festival");
    }
}

public sealed class CreateFoodValidator : AbstractValidator<CreateFoodCommand>
{
    public CreateFoodValidator()
    {
        RuleFor(c => c.ManagerId).NotEmpty();
        RuleFor(c => c.Input).SetValidator(new MenuFoodInputValidator());
    }
}

public sealed class UpdateFoodValidator : AbstractValidator<UpdateFoodCommand>
{
    public UpdateFoodValidator()
    {
        RuleFor(c => c.ManagerId).NotEmpty();
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Input).SetValidator(new MenuFoodInputValidator());
    }
}

public sealed class PatchFoodValidator : AbstractValidator<PatchFoodCommand>
{
    public PatchFoodValidator()
    {
        RuleFor(c => c.ManagerId).NotEmpty();
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Input).Must(input =>
            input.Discount.ValueKind == JsonValueKind.Null
            || (input.Discount.ValueKind == JsonValueKind.Undefined && input.Available is not null));
    }
}

public sealed class DeleteFoodValidator : AbstractValidator<DeleteFoodCommand>
{
    public DeleteFoodValidator()
    {
        RuleFor(c => c.ManagerId).NotEmpty();
        RuleFor(c => c.Id).NotEmpty();
    }
}

public sealed class MenuHandlers(IManagedRestaurants restaurants, IManagedMenu menu, TimeProvider clock)
    : IQueryHandler<GetPanelMenuQuery, Result<PanelMenuDto>>,
      ICommandHandler<CreateCategoryCommand, Result<PanelCategoryDto>>,
      ICommandHandler<RenameCategoryCommand, Result<PanelCategoryDto>>,
      ICommandHandler<DeleteCategoryCommand, Result>,
      ICommandHandler<CreateFoodCommand, Result<PanelFoodDto>>,
      ICommandHandler<UpdateFoodCommand, Result<PanelFoodDto>>,
      ICommandHandler<PatchFoodCommand, Result<PanelFoodDto>>,
      ICommandHandler<DeleteFoodCommand, Result>
{
    public async ValueTask<Result<PanelMenuDto>> Handle(GetPanelMenuQuery query, CancellationToken cancellationToken)
    {
        var restaurant = await restaurants.FindAsync(query.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var data = await menu.ReadAsync(restaurant.Id, cancellationToken);
        var now = clock.GetUtcNow();
        return new PanelMenuDto(data.Categories.Select(CategoryDto).ToArray(), data.Foods.Select(f => FoodDto(f, now)).ToArray());
    }

    public async ValueTask<Result<PanelCategoryDto>> Handle(CreateCategoryCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await ForWriteAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        if (await menu.CategoryCountAsync(restaurant.Id, cancellationToken) >= MenuCategory.MaxPerRestaurant)
        {
            return CatalogErrors.MenuLimitReached;
        }

        var sort = await menu.NextSortAsync(restaurant.Id, cancellationToken);
        var created = MenuCategory.Create(restaurant.Id, command.Input.Label!, sort, clock.GetUtcNow());
        if (created.IsFailure)
        {
            return created.Error;
        }

        menu.Add(created.Value);
        return CategoryDto(created.Value);
    }

    public async ValueTask<Result<PanelCategoryDto>> Handle(RenameCategoryCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await ForWriteAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var category = await menu.FindCategoryAsync(restaurant.Id, command.Id, cancellationToken);
        if (category is null)
        {
            return CommonErrors.NotFound;
        }

        var updated = category.Rename(command.Input.Label!);
        return updated.IsSuccess ? CategoryDto(category) : updated.Error;
    }

    public async ValueTask<Result> Handle(DeleteCategoryCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await ForWriteAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var category = await menu.FindCategoryAsync(restaurant.Id, command.Id, cancellationToken);
        if (category is null)
        {
            return CommonErrors.NotFound;
        }

        if (await menu.HasLiveFoodsAsync(restaurant.Id, category.Id, cancellationToken))
        {
            return CatalogErrors.CategoryNotEmpty;
        }

        menu.Remove(category);
        return Result.Success();
    }

    public async ValueTask<Result<PanelFoodDto>> Handle(CreateFoodCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await ForWriteAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var input = command.Input;
        if (await menu.FindCategoryAsync(restaurant.Id, input.CategoryId!.Value, cancellationToken) is null)
        {
            return CatalogErrors.CategoryUnknown;
        }

        if (await menu.LiveFoodCountAsync(restaurant.Id, cancellationToken) >= Food.MaxPerRestaurant)
        {
            return CatalogErrors.MenuLimitReached;
        }

        var now = clock.GetUtcNow();
        var created = Food.Create(restaurant.Id, input.ToDomain(), restaurant.AllowExtras ? input.Groups : null, input.Discount?.ToDomain(), now);
        if (created.IsFailure)
        {
            return created.Error;
        }

        menu.Add(created.Value);
        return FoodDto(created.Value, now);
    }

    public async ValueTask<Result<PanelFoodDto>> Handle(UpdateFoodCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await ForWriteAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var food = await menu.FindFoodAsync(restaurant.Id, command.Id, cancellationToken);
        if (food is null)
        {
            return CommonErrors.NotFound;
        }

        var input = command.Input;
        if (await menu.FindCategoryAsync(restaurant.Id, input.CategoryId!.Value, cancellationToken) is null)
        {
            return CatalogErrors.CategoryUnknown;
        }

        var now = clock.GetUtcNow();
        var updated = food.Update(input.ToDomain(), restaurant.AllowExtras ? input.Groups : null, input.Discount?.ToDomain(), now);
        return updated.IsSuccess ? FoodDto(food, now) : updated.Error;
    }

    public async ValueTask<Result<PanelFoodDto>> Handle(PatchFoodCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await ForWriteAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var food = await menu.FindFoodAsync(restaurant.Id, command.Id, cancellationToken);
        if (food is null)
        {
            return CommonErrors.NotFound;
        }

        var now = clock.GetUtcNow();
        if (command.Input.Available is { } available)
        {
            food.SetAvailable(available, now);
        }

        if (command.Input.Discount.ValueKind == JsonValueKind.Null)
        {
            food.EndDiscount(now);
        }

        return FoodDto(food, now);
    }

    public async ValueTask<Result> Handle(DeleteFoodCommand command, CancellationToken cancellationToken)
    {
        var restaurant = await ForWriteAsync(command.ManagerId, cancellationToken);
        if (restaurant is null)
        {
            return CommonErrors.Forbidden;
        }

        var food = await menu.FindFoodAsync(restaurant.Id, command.Id, cancellationToken);
        if (food is null)
        {
            return CommonErrors.NotFound;
        }

        food.Delete(clock.GetUtcNow());
        return Result.Success();
    }

    private async Task<Restaurant?> ForWriteAsync(Guid managerId, CancellationToken ct)
    {
        var restaurant = await restaurants.FindAsync(managerId, ct);
        if (restaurant is not null)
        {
            await menu.LockAsync(restaurant.Id, ct);
        }

        return restaurant;
    }

    private static PanelCategoryDto CategoryDto(MenuCategory category) => new(category.Id, category.Label, category.Sort);

    private static PanelFoodDto FoodDto(Food food, DateTimeOffset now)
    {
        var discount = food.DiscountAt(now);
        return new PanelFoodDto(food.Id, food.CategoryId, food.Name, food.Description, food.Price, food.Art,
            food.Available, food.Groups.Select(g => new PanelGroupDto(g.Id, g.Title, g.Required, g.Max,
                g.Options.Select(o => new PanelOptionDto(o.Id, o.Name, o.Price, o.Available)).ToArray())).ToArray(),
            discount is null ? null : new PanelDiscountDto(discount.Price,
                discount.Label.ToString().ToLowerInvariant(), discount.EndsAt),
            food.PhotoStatus == PhotoStatus.None ? null : new PanelPhotoDto(food.PhotoStatus.ToString().ToLowerInvariant(),
                food.PhotoUrl, food.PhotoRejectReason));
    }
}
