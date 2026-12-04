// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Deletion;

/// <summary>
/// One batch of the anonymization job: profiles deleted at least
/// <see cref="CustomerProfile.RetentionAfterDeletion"/> ago lose their name and city, and their push devices.
/// Returns how many profiles were anonymized.
/// </summary>
public sealed record AnonymizeDeletedAccountsCommand(int BatchSize = 100) : ICommand<Result<int>>;

public sealed class AnonymizeDeletedAccountsCommandHandler(ICustomerProfileRepository profiles, IPushDeviceRepository devices, TimeProvider clock)
    : ICommandHandler<AnonymizeDeletedAccountsCommand, Result<int>>
{
    public ValueTask<Result<int>> Handle(AnonymizeDeletedAccountsCommand command, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}

public sealed class AnonymizeDeletedAccountsCommandValidator : AbstractValidator<AnonymizeDeletedAccountsCommand>
{
    public AnonymizeDeletedAccountsCommandValidator() => RuleFor(x => x.BatchSize).InclusiveBetween(1, 1000);
}
