using System.Reflection;
using Dokoon.BuildingBlocks.Application.Behaviors;
using FluentValidation;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Dokoon.BuildingBlocks.Application;

public static class DependencyInjection
{
    /// <summary>Registers the pipeline (outermost first) and every validator in the given assemblies.</summary>
    public static IServiceCollection AddDokoonApplication(
        this IServiceCollection services, params Assembly[] moduleApplicationAssemblies)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(LoggingBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(PermissionBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(TransactionBehavior<,>));

        var validators =
            from assembly in moduleApplicationAssemblies
            from type in assembly.GetTypes()
            where type is { IsAbstract: false, IsGenericTypeDefinition: false }
            from contract in type.GetInterfaces()
            where contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IValidator<>)
            select (contract, type);

        foreach (var (contract, type) in validators)
        {
            services.AddScoped(contract, type);
        }

        return services;
    }
}
