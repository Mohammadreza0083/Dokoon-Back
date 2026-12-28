using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Admin;

public sealed record AdminOrderReport(Guid Id, Guid OrderId, DateTimeOffset SubmittedAt, string Reason, bool Resolved);

public interface IAdminOrderReportStore
{
    Task<IReadOnlyList<AdminOrderReport>> ListAsync(Guid? cityId, CursorPosition? cursor, int take, CancellationToken ct);
    Task<Result> ResolveAsync(Guid id, Guid? cityId, string reason, DateTimeOffset now, CancellationToken ct);
}

public sealed record ListAdminOrderReports(Guid ActorUserId, string? Cursor, int Limit)
    : IQuery<Result<CursorPage<AdminOrderReport>>>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.ManageReports;
}

public sealed record ResolveAdminOrderReport(Guid ActorUserId, Guid Id, AdminOrderCancelInput Input) : ICommand<Result>, IAdminRequest
{
    public string Permission => AdminOrderPermissions.ManageReports;
}

public sealed class ListAdminOrderReportsValidator : AbstractValidator<ListAdminOrderReports>
{
    public ListAdminOrderReportsValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Cursor).Must(cursor => cursor is null || CursorCodec.TryDecode(cursor, out _));
        RuleFor(request => request.Limit).InclusiveBetween(1, 100);
    }
}

public sealed class ResolveAdminOrderReportValidator : AbstractValidator<ResolveAdminOrderReport>
{
    public ResolveAdminOrderReportValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class AdminOrderReports(IAdminCityScope scopes, IAdminOrderReportStore store,
    IAdminRiskConfirmation confirmation, IAdminAuditLog audit, TimeProvider clock)
    : IQueryHandler<ListAdminOrderReports, Result<CursorPage<AdminOrderReport>>>,
      ICommandHandler<ResolveAdminOrderReport, Result>
{
    public async ValueTask<Result<CursorPage<AdminOrderReport>>> Handle(ListAdminOrderReports request,
        CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        CursorPosition? cursor = CursorCodec.TryDecode(request.Cursor, out var position) ? position : null;
        var rows = await store.ListAsync(scope.CityId, cursor, request.Limit + 1, cancellationToken);
        var last = rows.Count > request.Limit ? rows[request.Limit - 1] : null;
        var next = last is null ? null : CursorCodec.Encode(new CursorPosition(last.SubmittedAt, last.Id));
        return new CursorPage<AdminOrderReport>(rows.Take(request.Limit).ToArray(), next);
    }

    public async ValueTask<Result> Handle(ResolveAdminOrderReport request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var verified = await confirmation.VerifyAsync(request.ActorUserId, request.Input.Password!, cancellationToken);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        var resolved = await store.ResolveAsync(request.Id, scope.CityId, request.Input.Reason!.Trim(), clock.GetUtcNow(), cancellationToken);
        if (resolved.IsSuccess)
        {
            await audit.WriteAsync(request.ActorUserId, "order.report.resolved", request.Id.ToString(), cancellationToken);
        }

        return resolved;
    }
}
