using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Customers.Domain.Addresses;
using FluentValidation;

namespace Dokoon.Modules.Customers.Application.Addresses;

public sealed class AddressInputValidator : AbstractValidator<AddressInput>
{
    public AddressInputValidator()
    {
        RuleFor(x => x.Title).Cascade(CascadeMode.Stop).NotEmpty().Must(t => t!.Trim().Length is >= 1 and <= Address.TitleMaxLength);
        RuleFor(x => x.FullText).Cascade(CascadeMode.Stop).NotEmpty().Must(t => t!.Trim().Length is >= 1 and <= Address.FullTextMaxLength);
        RuleFor(x => x.Plaque).MaximumLength(Address.PlaqueMaxLength);
        RuleFor(x => x.Unit).MaximumLength(Address.UnitMaxLength);
        RuleFor(x => x.RecipientName).Cascade(CascadeMode.Stop).NotEmpty().Must(t => t!.Trim().Length is >= 1 and <= Address.RecipientNameMaxLength);
        RuleFor(x => x.RecipientPhone).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Location).NotNull();
        RuleFor(x => x.Location!.Lat).InclusiveBetween(-90, 90).When(x => x.Location is not null);
        RuleFor(x => x.Location!.Lng).InclusiveBetween(-180, 180).When(x => x.Location is not null);
    }
}

public sealed class ListAddressesQueryValidator : AbstractValidator<ListAddressesQuery>
{
    public ListAddressesQueryValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Page).NotNull();
        RuleFor(x => x.Page.Limit).InclusiveBetween(1, PageRequestValidator.MaxLimit).When(x => x.Page is not null);
    }
}

public sealed class CreateAddressCommandValidator : AbstractValidator<CreateAddressCommand>
{
    public CreateAddressCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Input).NotNull().SetValidator(new AddressInputValidator());
    }
}

public sealed class UpdateAddressCommandValidator : AbstractValidator<UpdateAddressCommand>
{
    public UpdateAddressCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.AddressId).NotEmpty();
        RuleFor(x => x.Input).NotNull().SetValidator(new AddressInputValidator());
    }
}

public sealed class DeleteAddressCommandValidator : AbstractValidator<DeleteAddressCommand>
{
    public DeleteAddressCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.AddressId).NotEmpty();
    }
}
