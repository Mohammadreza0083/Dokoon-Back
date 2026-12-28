using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public sealed record FleetCommissionInput([property: JsonRequired] decimal? CommissionRate, string? Reason, string? Password)
{
    public override string ToString() => nameof(FleetCommissionInput);
}

public sealed record UpdateFleetCommission(Guid ActorUserId, Guid Id, FleetCommissionInput Input) : ICommand<Result<AdminFleetDto>>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.ManageFleets;
    public override string ToString() => nameof(UpdateFleetCommission);
}

public sealed class UpdateFleetCommissionValidator : AbstractValidator<UpdateFleetCommission>
{
    public UpdateFleetCommissionValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
        RuleFor(request => request.Input.CommissionRate).Must(rate => rate is null || FinanceCommission.ValidRate(rate.Value));
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(256);
    }
}

public sealed class UpdateFleetCommissionHandler(IAdminCityScope scopes, IAdminCourierReviewStore store,
    IAdminRiskConfirmation confirmation, IAdminAuditLog audit) : ICommandHandler<UpdateFleetCommission, Result<AdminFleetDto>>
{
    public async ValueTask<Result<AdminFleetDto>> Handle(UpdateFleetCommission request, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { CityId: null }) return CommonErrors.Forbidden;
        var confirmed = await confirmation.VerifyAsync(request.ActorUserId, request.Input.Password!, cancellationToken);
        if (confirmed.IsFailure) return confirmed.Error;
        var fleet = await store.FindFleetAsync(request.Id, null, cancellationToken);
        if (fleet is null) return CommonErrors.NotFound;
        var result = fleet.ChangeCommission(request.Input.CommissionRate, request.Input.Reason!.Trim());
        if (result.IsFailure) return result.Error;
        await audit.WriteAsync(request.ActorUserId, "fleet.commission.updated", request.Id.ToString(), cancellationToken);
        return AdminFleetDto.From(fleet);
    }
}
