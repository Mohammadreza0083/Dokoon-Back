using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Domain;
using Dokoon.Modules.Customers.Domain.Favorites;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Favorites;

public interface IFavoriteStore
{
    Task<bool> IsSavedAsync(Guid userId, Guid restaurantId, CancellationToken ct);
    Task<int> CountAsync(Guid userId, CancellationToken ct);
    Task RemoveAsync(Guid userId, Guid restaurantId, CancellationToken ct);
    Task<IReadOnlyList<FavoriteRestaurant>> CandidatesAsync(Guid userId, CursorPosition? after, CancellationToken ct);
    void Add(FavoriteRestaurant favorite);
}

public sealed record SaveFavoriteCommand(Guid UserId, Guid RestaurantId) : ICommand<Result>;
public sealed record DeleteFavoriteCommand(Guid UserId, Guid RestaurantId) : ICommand<Result>;
public sealed record ListFavoritesQuery(Guid UserId, PageRequest Page) : IQuery<Result<CursorPage<RestaurantCardDto>>>;

public sealed class SaveFavoriteValidator : AbstractValidator<SaveFavoriteCommand>
{
    public SaveFavoriteValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
    }
}

public sealed class DeleteFavoriteValidator : AbstractValidator<DeleteFavoriteCommand>
{
    public DeleteFavoriteValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
    }
}

public sealed class ListFavoritesValidator : AbstractValidator<ListFavoritesQuery>
{
    public ListFavoritesValidator()
    {
        RuleFor(c => c.UserId).NotEmpty();
        RuleFor(c => c.Page).SetValidator(new PageRequestValidator());
    }
}

public sealed class FavoriteHandlers(IFavoriteStore store, ICustomerProfileRepository profiles, IRestaurantCatalog catalog,
    IRestaurantCards cards, TimeProvider clock)
    : ICommandHandler<SaveFavoriteCommand, Result>, ICommandHandler<DeleteFavoriteCommand, Result>,
      IQueryHandler<ListFavoritesQuery, Result<CursorPage<RestaurantCardDto>>>
{
    public const int Limit = 200;

    public async ValueTask<Result> Handle(SaveFavoriteCommand command, CancellationToken cancellationToken)
    {
        // The profile is locked in the command transaction, serializing saves with account deletion and each other.
        var profile = await profiles.GetOrCreateAsync(command.UserId, cancellationToken);
        if (profile.IsDeleted)
        {
            return CustomerErrors.AccountDeleted;
        }

        if (!await catalog.IsVisibleAsync(command.RestaurantId, cancellationToken))
        {
            return CommonErrors.NotFound;
        }

        if (await store.IsSavedAsync(command.UserId, command.RestaurantId, cancellationToken))
        {
            return Result.Success();
        }

        if (await store.CountAsync(command.UserId, cancellationToken) >= Limit)
        {
            return CustomerErrors.FavoriteLimitReached;
        }

        store.Add(new FavoriteRestaurant(command.UserId, command.RestaurantId, clock.GetUtcNow()));
        return Result.Success();
    }

    public async ValueTask<Result> Handle(DeleteFavoriteCommand command, CancellationToken cancellationToken)
    {
        await store.RemoveAsync(command.UserId, command.RestaurantId, cancellationToken);
        return Result.Success();
    }

    public async ValueTask<Result<CursorPage<RestaurantCardDto>>> Handle(ListFavoritesQuery query, CancellationToken cancellationToken)
    {
        var after = CursorCodec.TryDecode(query.Page.Cursor, out var position) ? position : (CursorPosition?)null;
        var candidates = await store.CandidatesAsync(query.UserId, after, cancellationToken);
        var visible = await cards.CardsAsync(candidates.Select(f => f.RestaurantId).ToArray(), null, query.UserId, cancellationToken);
        var ordered = candidates.Where(f => visible.ContainsKey(f.RestaurantId)).Take(query.Page.Limit + 1).ToArray();
        return CursorPaging.ToPage(ordered, query.Page.Limit,
            f => new CursorPosition(f.CreatedAt, f.RestaurantId), f => visible[f.RestaurantId]);
    }
}
