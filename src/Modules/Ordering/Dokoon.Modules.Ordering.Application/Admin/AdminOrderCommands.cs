using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Admin;

public sealed record AdminOrderCancelInput(string? Reason, string? Password)
{
    public override string ToString() => nameof(AdminOrderCancelInput);
}
public sealed record AdminOrderCallInput(string? Party, string? Outcome, string? Note)
{
    public override string ToString() => nameof(AdminOrderCallInput);
}
public sealed record AdminOrderCourierInput(Guid CourierId);

public sealed record CancelAdminOrder(Guid ActorUserId, Guid Id, AdminOrderCancelInput Input)
    : ICommand<Result<AdminOrderDetail>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Manage;
}
public sealed record AddAdminOrderCall(Guid ActorUserId, Guid Id, AdminOrderCallInput Input)
    : ICommand<Result<AdminOrderCallDto>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Manage;
}
public sealed record AssignAdminOrderCourier(Guid ActorUserId, Guid Id, AdminOrderCourierInput Input)
    : ICommand<Result<AdminOrderDetail>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.Manage;
}

public sealed class CancelAdminOrderValidator : AbstractValidator<CancelAdminOrder>
{
    public CancelAdminOrderValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => (x.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(x => x.Input.Password).NotEmpty().MaximumLength(256);
    }
}
public sealed class AddAdminOrderCallValidator : AbstractValidator<AddAdminOrderCall>
{
    public AddAdminOrderCallValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Input.Party).Must(value => value is "CUSTOMER" or "RESTAURANT" or "COURIER");
        RuleFor(x => x.Input.Outcome).Must(value => value is "ANSWERED" or "NO_ANSWER" or "BUSY" or "WRONG_NUMBER" or "CALL_LATER");
        RuleFor(x => x.Input.Note).NotNull().MaximumLength(500);
    }
}
public sealed class AssignAdminOrderCourierValidator : AbstractValidator<AssignAdminOrderCourier>
{
    public AssignAdminOrderCourierValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Input.CourierId).NotEmpty();
    }
}

public sealed class AdminOrderCommands(IAdminCityScope scopes, IAdminOrderStore store, IAdminRiskConfirmation confirmation,
    AdminOrderPresentation presentation, IAdminAuditLog audit, IEnumerable<IOrderManualDispatch> assignments, TimeProvider clock)
    : ICommandHandler<CancelAdminOrder, Result<AdminOrderDetail>>,
      ICommandHandler<AddAdminOrderCall, Result<AdminOrderCallDto>>,
      ICommandHandler<AssignAdminOrderCourier, Result<AdminOrderDetail>>
{
    private static readonly Error DispatchUnavailable = new("COURIER_ASSIGNMENT_UNAVAILABLE",
        "Manual courier assignment is unavailable.", ErrorKind.Conflict);
    private static readonly Error NotLoghmechiOrder = new("NOT_LOGHMECHI_ORDER",
        "Only Loghme Chi delivery orders can be assigned here.", ErrorKind.Validation);

    public async ValueTask<Result<AdminOrderDetail>> Handle(CancelAdminOrder request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var order = await store.GetAsync(request.Id, scope.CityId, tracked: true, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var verified = await confirmation.VerifyAsync(request.ActorUserId, request.Input.Password!, cancellationToken);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        var canceled = order.CancelByAdmin(request.ActorUserId, request.Input.Reason!.Trim(), clock.GetUtcNow());
        if (canceled.IsFailure)
        {
            return canceled.Error;
        }

        await audit.WriteAsync(request.ActorUserId, "order.canceled", request.Id.ToString(), cancellationToken);
        return await presentation.DetailAsync(order, cancellationToken);
    }

    public async ValueTask<Result<AdminOrderCallDto>> Handle(AddAdminOrderCall request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var order = await store.GetAsync(request.Id, scope.CityId, tracked: false, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        var call = AdminOrderCall.Record(order.Id, request.ActorUserId, clock.GetUtcNow(), request.Input.Party!,
            request.Input.Outcome!, request.Input.Note!.Trim());
        store.AddCall(call);
        await audit.WriteAsync(request.ActorUserId, "order.call.recorded", order.Id.ToString(), cancellationToken);
        return new AdminOrderCallDto(call.Id, call.At, call.ActorId.ToString(), call.Party, call.Outcome, call.Note);
    }

    public async ValueTask<Result<AdminOrderDetail>> Handle(AssignAdminOrderCourier request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var order = await store.GetAsync(request.Id, scope.CityId, tracked: false, cancellationToken);
        if (order is null)
        {
            return CommonErrors.NotFound;
        }

        if (order.Fulfillment != Order.Delivery || order.CourierMode != Order.CourierLoghmechi)
        {
            return NotLoghmechiOrder;
        }

        var dispatcher = assignments.SingleOrDefault();
        if (dispatcher is null || order.Status is not (OrderStatus.Ready or OrderStatus.Preparing))
        {
            return DispatchUnavailable;
        }

        var assigned = await dispatcher.AssignAsync(order.Id, order.Address.CityId, request.Input.CourierId, cancellationToken);
        if (assigned.IsFailure)
        {
            return assigned.Error;
        }

        await audit.WriteAsync(request.ActorUserId, "order.courier.assigned", order.Id.ToString(), cancellationToken);
        var detail = await presentation.DetailAsync(order, cancellationToken);
        return detail with { Courier = new AdminOrderCourier(assigned.Value.UserId, assigned.Value.Name, assigned.Value.PhoneMasked) };
    }
}
