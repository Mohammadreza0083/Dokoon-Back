using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Devices;

/// <summary>
/// POST /me/devices: upsert on the token's hash. Over <see cref="PushDevice.MaxPerCustomer"/> the least
/// recently seen device of the customer is removed. The token never reaches a log.
/// </summary>
public sealed record RegisterDeviceCommand(Guid UserId, string Channel, string Token, string? Platform, Guid? SessionId = null) : ICommand<Result>
{
    /// <summary>The token is a secret: keep it out of logs and exception messages.</summary>
    public override string ToString() => $"RegisterDeviceCommand {{ UserId = {UserId}, Channel = {Channel}, Platform = {Platform} }}";
}

public sealed class RegisterDeviceCommandHandler(IPushDeviceRepository devices, IPushTokenProtector protector, TimeProvider clock)
    : ICommandHandler<RegisterDeviceCommand, Result>
{
    public async ValueTask<Result> Handle(RegisterDeviceCommand command, CancellationToken cancellationToken)
    {
        var hash = protector.Hash(command.Token);
        await devices.LockRegistrationAsync(command.UserId, hash, cancellationToken);
        var now = clock.GetUtcNow();
        var current = await devices.FindByTokenHashAsync(hash, cancellationToken);
        if (current?.UserId == command.UserId)
        {
            current.Refresh(command.UserId, command.Channel, command.Platform, now, command.SessionId);
            return Result.Success();
        }

        var owned = await devices.ForUserAsync(command.UserId, cancellationToken);
        var removeCount = owned.Count - PushDevice.MaxPerCustomer + 1;
        foreach (var oldest in owned.OrderBy(d => d.LastSeenAt).ThenBy(d => d.Id).Take(removeCount))
        {
            devices.Remove(oldest);
        }

        if (current is null)
        {
            devices.Add(PushDevice.Register(command.UserId, command.Channel, command.Platform, hash, protector.Protect(command.Token), now, command.SessionId));
        }
        else
        {
            current.Refresh(command.UserId, command.Channel, command.Platform, now, command.SessionId);
        }

        return Result.Success();
    }
}

public sealed class RegisterDeviceCommandValidator : AbstractValidator<RegisterDeviceCommand>
{
    public const int TokenMaxLength = 4096;

    public RegisterDeviceCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Channel).Must(c => PushChannels.All.Contains(c));
        RuleFor(x => x.Token).NotEmpty().MaximumLength(TokenMaxLength);
        RuleFor(x => x.Platform!).Must(p => PushPlatforms.All.Contains(p)).When(x => x.Platform is not null);
    }
}
