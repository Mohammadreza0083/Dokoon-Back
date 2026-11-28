using FluentValidation;

namespace Dokoon.Modules.ModuleName.Application.GetModuleName;

public sealed class GetModuleNameQueryValidator : AbstractValidator<GetModuleNameQuery>
{
    public GetModuleNameQueryValidator() => RuleFor(x => x.Id).NotEmpty().MaximumLength(64);
}
