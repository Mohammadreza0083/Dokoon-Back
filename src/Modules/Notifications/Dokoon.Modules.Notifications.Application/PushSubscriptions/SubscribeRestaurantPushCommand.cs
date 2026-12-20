using Dokoon.Modules.Catalog.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Notifications.Application.PushSubscriptions;

public sealed record SubscribeRestaurantPushCommand(Guid RestaurantId, Guid ManagerUserId, string Provider, string Token) : ICommand<Result>
{
    public override string ToString() => nameof(SubscribeRestaurantPushCommand);
}

public interface IRestaurantPushSubscriptions
{
    bool IsValid(string provider, string token);
    Task RegisterAsync(Guid restaurantId, Guid managerId, string provider, string token, CancellationToken ct);
}

public sealed class SubscribeRestaurantPushCommandValidator : AbstractValidator<SubscribeRestaurantPushCommand>
{
    public SubscribeRestaurantPushCommandValidator(IRestaurantPushSubscriptions subscriptions)
    {
        RuleFor(x => x.ManagerUserId).NotEmpty();
        RuleFor(x => x.Provider).Must(provider => provider is "webpush" or "fcm").WithMessage("The provider is not supported.");
        RuleFor(x => x.Token).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(4096)
            .Must((request, token) => subscriptions.IsValid(request.Provider, token))
            .WithMessage("The push token is invalid.");
    }
}

public sealed class SubscribeRestaurantPushCommandHandler(IRestaurantCatalog catalog, IRestaurantPushSubscriptions subscriptions)
    : ICommandHandler<SubscribeRestaurantPushCommand, Result>
{
    public async ValueTask<Result> Handle(SubscribeRestaurantPushCommand request, CancellationToken cancellationToken)
    {
        if (await catalog.RestaurantOfManagerAsync(request.ManagerUserId, cancellationToken) is not { } restaurantId
            || (request.RestaurantId != Guid.Empty && request.RestaurantId != restaurantId))
        {
            return CommonErrors.Forbidden;
        }

        await subscriptions.RegisterAsync(restaurantId, request.ManagerUserId, request.Provider, request.Token, cancellationToken);
        return Result.Success();
    }
}
