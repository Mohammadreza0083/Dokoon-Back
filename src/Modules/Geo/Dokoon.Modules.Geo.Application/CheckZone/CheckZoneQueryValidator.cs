using FluentValidation;

namespace Dokoon.Modules.Geo.Application.CheckZone;

public sealed class CheckZoneQueryValidator : AbstractValidator<CheckZoneQuery>
{
    public CheckZoneQueryValidator()
    {
        // InclusiveBetween is false for NaN, so NaN is refused too.
        RuleFor(x => x.Lat).InclusiveBetween(-90, 90);
        RuleFor(x => x.Lng).InclusiveBetween(-180, 180);
    }
}
