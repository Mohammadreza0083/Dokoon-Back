// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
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
public sealed record RegisterDeviceCommand(Guid UserId, string Channel, string Token, string? Platform) : ICommand<Result>
{
    /// <summary>The token is a secret: keep it out of logs and exception messages.</summary>
    public override string ToString() => $"RegisterDeviceCommand {{ UserId = {UserId}, Channel = {Channel}, Platform = {Platform} }}";
}

public sealed class RegisterDeviceCommandHandler(IPushDeviceRepository devices, IPushTokenProtector protector, TimeProvider clock)
    : ICommandHandler<RegisterDeviceCommand, Result>
{
    public ValueTask<Result> Handle(RegisterDeviceCommand command, CancellationToken cancellationToken) => throw new NotImplementedException();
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
