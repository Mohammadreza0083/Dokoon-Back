using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.BuildingBlocks.Application.Behaviors;

/// <summary>
/// For <see cref="IAdminRequest"/> messages only: answers <see cref="CommonErrors.Forbidden"/> unless the
/// actor holds the permission. No checker registered means deny. Every other message passes straight through.
/// </summary>
public sealed class PermissionBehavior<TMessage, TResponse>(IServiceProvider services) : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
    where TResponse : IFailureFactory<TResponse>
{
    public async ValueTask<TResponse> Handle(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        if (message is not IAdminRequest guarded)
        {
            return await next(message, cancellationToken);
        }

        var checker = services.GetService<IPermissionChecker>();
        if (guarded.ActorUserId == Guid.Empty || checker is null ||
            !await checker.HasAsync(guarded.ActorUserId, guarded.Permission, cancellationToken))
        {
            return TResponse.Failure(CommonErrors.Forbidden);
        }

        return await next(message, cancellationToken);
    }
}
