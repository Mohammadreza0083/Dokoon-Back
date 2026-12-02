using Dokoon.SharedKernel;
using Mediator;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.BuildingBlocks.Application.Behaviors;

/// <summary>
/// Wraps commands (never queries) in the owning module's unit of work, except commands marked
/// <see cref="INonTransactionalCommand"/>, which save their own rows after their slow work.
/// </summary>
public sealed class TransactionBehavior<TMessage, TResponse>(IServiceProvider services)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
{
    private const string ModulePrefix = "Dokoon.Modules.";

    public async ValueTask<TResponse> Handle(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        if (message is not IBaseCommand or INonTransactionalCommand)
        {
            return await next(message, cancellationToken);
        }

        var unitOfWork = services.GetRequiredKeyedService<IUnitOfWork>(ModuleName());
        await unitOfWork.BeginAsync(cancellationToken);
        TResponse response;
        try
        {
            response = await next(message, cancellationToken);
            if (response is not IResultBase { IsFailure: true })
            {
                await unitOfWork.CommitAsync(cancellationToken);
                return response;
            }
        }
        catch
        {
            await unitOfWork.RollbackAsync(CancellationToken.None);
            throw;
        }

        await unitOfWork.RollbackAsync(cancellationToken);
        return response;
    }

    private static string ModuleName()
    {
        var ns = typeof(TMessage).Namespace ?? string.Empty;
        return ns.StartsWith(ModulePrefix, StringComparison.Ordinal)
            ? ns[ModulePrefix.Length..].Split('.')[0]
            : throw new InvalidOperationException($"Command {typeof(TMessage).FullName} is not inside a module namespace.");
    }
}
