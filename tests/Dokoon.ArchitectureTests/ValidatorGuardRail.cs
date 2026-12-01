using System.Reflection;
using FluentValidation;
using Mediator;

namespace Dokoon.ArchitectureTests;

internal static class ValidatorGuardRail
{
    /// <summary>Names of requests that carry input but have no validator in their assembly.</summary>
    public static IEnumerable<string> MissingValidators(Assembly assembly)
    {
        var types = assembly.GetTypes();
        var validated = types
            .Where(t => !t.IsAbstract)
            .SelectMany(t => t.GetInterfaces())
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IValidator<>))
            .Select(i => i.GetGenericArguments()[0])
            .ToHashSet();

        return types
            .Where(t => !t.IsAbstract && typeof(IMessage).IsAssignableFrom(t))
            .Where(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance).Length > 0)
            .Where(t => !validated.Contains(t))
            .Select(t => t.Name);
    }
}
