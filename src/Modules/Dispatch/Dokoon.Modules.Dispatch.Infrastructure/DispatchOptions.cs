// TDD skeleton (E7)
using Dokoon.Modules.Dispatch.Domain;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Dispatch.Infrastructure;


public sealed class DispatchOptionsValidator : IValidateOptions<DispatchOptions>
{
    public ValidateOptionsResult Validate(string? name, DispatchOptions options) => throw new NotImplementedException();
}
