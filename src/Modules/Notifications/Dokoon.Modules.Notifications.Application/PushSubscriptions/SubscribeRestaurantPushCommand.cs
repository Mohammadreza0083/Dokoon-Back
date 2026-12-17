// TDD skeleton (E9)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Notifications.Application.PushSubscriptions;

public sealed record SubscribeRestaurantPushCommand(Guid RestaurantId, Guid ManagerUserId, string Provider, string Token) : ICommand<Result>
{
    public override string ToString() => nameof(SubscribeRestaurantPushCommand);
}

public sealed class SubscribeRestaurantPushCommandValidator : AbstractValidator<SubscribeRestaurantPushCommand>;

public sealed class SubscribeRestaurantPushCommandHandler : ICommandHandler<SubscribeRestaurantPushCommand, Result>
{
    public ValueTask<Result> Handle(SubscribeRestaurantPushCommand request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
