using Dokoon.Modules.Customers.Domain.Profiles;
using FluentValidation;

namespace Dokoon.Modules.Customers.Application.Me;

public sealed class GetMeQueryValidator : AbstractValidator<GetMeQuery>
{
    public GetMeQueryValidator() => RuleFor(x => x.UserId).NotEmpty();
}

public sealed class UpdateMeCommandValidator : AbstractValidator<UpdateMeCommand>
{
    public UpdateMeCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Name!).Must(n => n.Trim().Length is >= 1 and <= CustomerProfile.NameMaxLength)
            .When(x => x.Name is not null).WithMessage("The name must be 1 to 60 characters.");
        RuleFor(x => x.ReferralCode!).Matches("^[A-Za-z0-9]{6,12}$").When(x => x.ReferralCode is not null);
        RuleFor(x => x.CityId!.Value).NotEmpty().When(x => x.CityId is not null);
    }
}

public sealed class DeleteAccountCommandValidator : AbstractValidator<DeleteAccountCommand>
{
    public DeleteAccountCommandValidator() => RuleFor(x => x.UserId).NotEmpty();
}
