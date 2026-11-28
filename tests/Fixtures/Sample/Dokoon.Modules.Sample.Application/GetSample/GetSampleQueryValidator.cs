using FluentValidation;

namespace Dokoon.Modules.Sample.Application.GetSample;

public sealed class GetSampleQueryValidator : AbstractValidator<GetSampleQuery>
{
    public GetSampleQueryValidator() => RuleFor(x => x.Id).NotEmpty().MaximumLength(64);
}
