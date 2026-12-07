using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Deletion;

/// <summary>
/// One batch of the anonymization job: profiles deleted at least
/// <see cref="CustomerProfile.RetentionAfterDeletion"/> ago lose their name and city, push devices, and saved addresses.
/// Returns how many profiles were anonymized.
/// </summary>
public sealed record AnonymizeDeletedAccountsCommand(int BatchSize = 100) : ICommand<Result<int>>;

public sealed class AnonymizeDeletedAccountsCommandHandler(ICustomerProfileRepository profiles, IPushDeviceRepository devices, IAddressRepository addresses, TimeProvider clock)
    : ICommandHandler<AnonymizeDeletedAccountsCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(AnonymizeDeletedAccountsCommand command, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var due = await profiles.DueForAnonymizationAsync(now - CustomerProfile.RetentionAfterDeletion, command.BatchSize, cancellationToken);
        var count = 0;
        foreach (var profile in due)
        {
            if (!profile.TryAnonymize(now))
            {
                continue;
            }

            foreach (var device in await devices.ForUserAsync(profile.Id, cancellationToken))
            {
                devices.Remove(device);
            }

            await addresses.PurgeAsync(profile.Id, cancellationToken);
            count++;
        }

        return count;
    }
}

public sealed class AnonymizeDeletedAccountsCommandValidator : AbstractValidator<AnonymizeDeletedAccountsCommand>
{
    public AnonymizeDeletedAccountsCommandValidator() => RuleFor(x => x.BatchSize).InclusiveBetween(1, 1000);
}
