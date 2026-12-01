using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.BuildingBlocks.Application.Behaviors;

public sealed class ValidationBehavior<TMessage, TResponse>(IEnumerable<IValidator<TMessage>> validators)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : IMessage
    where TResponse : IFailureFactory<TResponse>
{
    public async ValueTask<TResponse> Handle(
        TMessage message, MessageHandlerDelegate<TMessage, TResponse> next, CancellationToken cancellationToken)
    {
        // Sequential on purpose: async rules may share a DbContext.
        var failures = new List<(string Field, string Message)>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(message, cancellationToken);
            failures.AddRange(result.Errors.Select(e => (CamelCase(e.PropertyName), e.ErrorMessage)));
        }

        if (failures.Count == 0)
        {
            return await next(message, cancellationToken);
        }

        IReadOnlyDictionary<string, string[]> fields = failures
            .GroupBy(f => f.Field, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(f => f.Message).ToArray(), StringComparer.Ordinal);

        return TResponse.Failure(CommonErrors.Validation(fields));
    }

    private static string CamelCase(string path)
        => string.Join('.', path.Split('.').Select(s => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..]));
}
