using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public sealed record SuspendAdminFleet(Guid ActorUserId, Guid Id, CourierSuspensionInput Input) : ICommand<Result>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.ManageFleets;
}

public sealed class SuspendAdminFleetValidator : AbstractValidator<SuspendAdminFleet>
{
    public SuspendAdminFleetValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
        RuleFor(request => request.Input.Suspended).NotNull();
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(256);
    }
}

public sealed class SuspendAdminFleetHandler(IAdminCityScope scopes, IAdminCourierReviewStore store,
    IAdminRiskConfirmation confirmation, IAdminAuditLog audit) : ICommandHandler<SuspendAdminFleet, Result>
{
    public async ValueTask<Result> Handle(SuspendAdminFleet request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var fleet = await store.FindFleetAsync(request.Id, scope.CityId, cancellationToken);
        if (fleet is null)
        {
            return CommonErrors.NotFound;
        }

        var confirmed = await confirmation.VerifyAsync(request.ActorUserId, request.Input.Password!, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        if (request.Input.Suspended == true)
        {
            fleet.Suspend();
        }
        else
        {
            fleet.Activate();
        }

        await audit.WriteAsync(request.ActorUserId,
            request.Input.Suspended == true ? "fleet.suspended" : "fleet.reinstated",
            request.Id.ToString(), cancellationToken);
        return Result.Success();
    }
}
