using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;
using Riok.Mapperly.Abstractions;

namespace Dokoon.Modules.Payments.Application.Refunds;

public interface IAdminRefundStore
{
    Task<IReadOnlyList<Refund>> ListAsync(RefundStatus? status, CursorPosition? cursor, int take, CancellationToken ct);
    Task<Refund?> LockAsync(Guid id, CancellationToken ct);
}

public sealed record ListRefundsQuery(string? Status, string? Cursor, Guid ActorUserId)
    : IQuery<Result<RefundPageDto>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed class ListRefundsQueryValidator : AbstractValidator<ListRefundsQuery>
{
    public ListRefundsQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Status).Must(status => RefundMapping.ParseStatus(status) is not null)
            .When(query => query.Status is not null).WithMessage("The refund status is not valid.");
        RuleFor(query => query.Cursor).Must(cursor => CursorCodec.TryDecode(cursor, out _))
            .When(query => query.Cursor is not null).WithMessage("The cursor is not valid.");
    }
}

public sealed class ListRefundsQueryHandler(IAdminRefundStore refunds, IAdminCityScope scopes, IOrderPaymentView orders)
    : IQueryHandler<ListRefundsQuery, Result<RefundPageDto>>
{
    private const int PageSize = 20;

    public async ValueTask<Result<RefundPageDto>> Handle(ListRefundsQuery request, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { } scope)
        {
            return CommonErrors.Forbidden;
        }

        var hasCursor = CursorCodec.TryDecode(request.Cursor, out var cursor);
        var status = RefundMapping.ParseStatus(request.Status);
        var rows = scope.CityId is { } city
            ? await CityRowsAsync(city, status, hasCursor ? cursor : null, cancellationToken)
            : await refunds.ListAsync(status, hasCursor ? cursor : null, PageSize + 1, cancellationToken);
        var page = rows.Take(PageSize).Select(RefundMapping.ToDto).ToArray();
        var next = rows.Count > PageSize
            ? CursorCodec.Encode(new CursorPosition(page[^1].CreatedAt, page[^1].Id))
            : null;
        return new RefundPageDto(page, next);
    }

    private async Task<IReadOnlyList<Refund>> CityRowsAsync(Guid city, RefundStatus? status, CursorPosition? cursor,
        CancellationToken ct)
    {
        // Filter before paging. The stored cursor for the next public page remains the last visible refund.
        var visible = new List<Refund>(PageSize + 1);
        while (visible.Count <= PageSize)
        {
            var rows = await refunds.ListAsync(status, cursor, PageSize + 1, ct);
            if (rows.Count == 0) break;

            var local = (await orders.GetAsync(rows.Select(row => row.OrderId).Distinct().ToArray(), ct))
                .Where(order => order.CityId == city).Select(order => order.OrderId).ToHashSet();
            visible.AddRange(rows.Where(row => local.Contains(row.OrderId)).Take(PageSize + 1 - visible.Count));
            if (rows.Count < PageSize + 1) break;
            var last = rows[^1];
            cursor = new CursorPosition(last.CreatedAt, last.Id);
        }

        return visible;
    }
}

public sealed record CompleteRefundCommand(Guid Id, string BankReference, Guid ActorUserId)
    : ICommand<Result<RefundDto>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed class CompleteRefundCommandValidator : AbstractValidator<CompleteRefundCommand>
{
    public CompleteRefundCommandValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.BankReference).Must(Refund.IsValidBankReference)
            .WithMessage("The bank reference must contain 4 to 64 valid characters.");
    }
}

public sealed class CompleteRefundCommandHandler(IAdminRefundStore refunds, IAdminAuditLog audit, TimeProvider clock,
    IAdminCityScope scopes, IOrderPaymentView orders)
    : ICommandHandler<CompleteRefundCommand, Result<RefundDto>>
{
    public async ValueTask<Result<RefundDto>> Handle(CompleteRefundCommand request, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { } scope)
        {
            return CommonErrors.Forbidden;
        }

        var refund = await refunds.LockAsync(request.Id, cancellationToken);
        if (refund is null)
        {
            return CommonErrors.NotFound;
        }

        if (scope.CityId is { } city && !(await orders.GetAsync([refund.OrderId], cancellationToken))
            .Any(order => order.OrderId == refund.OrderId && order.CityId == city))
        {
            // Foreign IDs and missing order ownership are indistinguishable from unknown refund IDs.
            return CommonErrors.NotFound;
        }

        var completed = refund.Complete(request.BankReference, request.ActorUserId, clock.GetUtcNow());
        if (completed.IsFailure)
        {
            return completed.Error;
        }

        await audit.WriteAsync(request.ActorUserId, "payments.refund.completed", refund.Id.ToString(), cancellationToken);
        return RefundMapping.ToDto(refund);
    }
}

public sealed record RefundDto(Guid Id, Guid OrderId, long Amount, string Reason, string Status, DateTimeOffset CreatedAt);
public sealed record RefundPageDto(IReadOnlyList<RefundDto> Items, string? NextCursor);
public sealed record CompleteRefundBody(string BankReference);

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class RefundMapping
{
    public static RefundStatus? ParseStatus(string? status) => status switch
    {
        "pending" => RefundStatus.Pending,
        "manual_required" => RefundStatus.ManualRequired,
        "succeeded" => RefundStatus.Succeeded,
        "failed" => RefundStatus.Failed,
        _ => null
    };

    [MapProperty(nameof(Refund.AmountToman), nameof(RefundDto.Amount))]
    [MapProperty(nameof(Refund.Status), nameof(RefundDto.Status), Use = nameof(ToStatus))]
    public static partial RefundDto ToDto(Refund refund);

    private static string ToStatus(RefundStatus status) => status switch
    {
        RefundStatus.Pending => "pending",
        RefundStatus.ManualRequired => "manual_required",
        RefundStatus.Succeeded => "succeeded",
        RefundStatus.Failed => "failed",
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };
}
