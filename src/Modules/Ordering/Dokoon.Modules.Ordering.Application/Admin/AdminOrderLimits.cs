using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Admin;

public sealed record GetAdminOrderLimits(Guid ActorUserId) : IQuery<Result<OrderStuckLimits>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Read;
}

public sealed record AdminOrderLimitsInput(int? PaymentUnknownMin, int? RestaurantMin, int? CourierMin,
    int? CustomerMin, string? Reason, string? Password)
{
    public override string ToString() => nameof(AdminOrderLimitsInput);
}

public sealed record SaveAdminOrderLimits(Guid ActorUserId, AdminOrderLimitsInput Input, string? RemoteIpAddress)
    : ICommand<Result<OrderStuckLimits>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Manage;
}

public sealed class GetAdminOrderLimitsValidator : AbstractValidator<GetAdminOrderLimits>
{
    public GetAdminOrderLimitsValidator() => RuleFor(request => request.ActorUserId).NotEmpty();
}

public sealed class SaveAdminOrderLimitsValidator : AbstractValidator<SaveAdminOrderLimits>
{
    public SaveAdminOrderLimitsValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Input.PaymentUnknownMin).NotNull().InclusiveBetween(1, 240);
        RuleFor(request => request.Input.RestaurantMin).NotNull().InclusiveBetween(1, 240);
        RuleFor(request => request.Input.CourierMin).NotNull().InclusiveBetween(1, 240);
        RuleFor(request => request.Input.CustomerMin).NotNull().InclusiveBetween(1, 240);
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(request => request.RemoteIpAddress).MaximumLength(64);
    }
}

public interface IAdminOrderLimitStore : IOrderStuckPolicy
{
    Task AppendAsync(OrderStuckLimits limits, Guid actorUserId, DateTimeOffset at, string reason, string? ip, CancellationToken ct);
}

public sealed class AdminOrderLimitsHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation,
    IAdminOrderLimitStore policies, TimeProvider clock)
    : IQueryHandler<GetAdminOrderLimits, Result<OrderStuckLimits>>,
        ICommandHandler<SaveAdminOrderLimits, Result<OrderStuckLimits>>
{
    private static readonly Error ForbiddenRole = new("FORBIDDEN_ROLE",
        "Only a global administrator can change order limits.", ErrorKind.Forbidden);

    public async ValueTask<Result<OrderStuckLimits>> Handle(GetAdminOrderLimits request, CancellationToken cancellationToken)
        => await scopes.GetAsync(request.ActorUserId, cancellationToken) is null
            ? CommonErrors.Forbidden : await policies.ReadAsync(cancellationToken);

    public async ValueTask<Result<OrderStuckLimits>> Handle(SaveAdminOrderLimits request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        if (scope.CityId is not null)
        {
            return ForbiddenRole;
        }

        var verified = await confirmation.VerifyAsync(request.ActorUserId, request.Input.Password!, cancellationToken);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        var limits = new OrderStuckLimits(request.Input.PaymentUnknownMin!.Value, request.Input.RestaurantMin!.Value,
            request.Input.CourierMin!.Value, request.Input.CustomerMin!.Value);
        await policies.AppendAsync(limits, request.ActorUserId, clock.GetUtcNow(), request.Input.Reason!.Trim(),
            request.RemoteIpAddress, cancellationToken);
        return limits;
    }
}
