using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Onboarding.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Support.Domain;
using Dokoon.SharedKernel;
using Dokoon.SharedKernel.Text;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Support.Application;

public sealed record AdminTicketDto(Guid Id, string Number, string RequesterRole, string RequesterName,
    Guid? OrderId, string? OrderNumber, string ReasonCode, string Status, string Priority, bool Archived,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, Guid? CityId, string ReasonLabel,
    IReadOnlyList<MessageDto>? Messages = null, AdminTicketOrder? Order = null);
public sealed record AdminTicketOrder(string Number, string Status, string FulfillmentType, string? DeliveryProvider,
    string PayMethod, string PaymentStatus, long Total, string RestaurantName);
public sealed record InboxPage(int Page, int PageSize, int Total, IReadOnlyList<AdminTicketDto> Items);
public sealed record InboxQuery(Guid ActorUserId, Guid? CityId, string? Role, string? Status, string? ReasonCode,
    string? Q, bool Archived, int Page, int PageSize) : IQuery<Result<InboxPage>>, IAdminRequest
{
    public const string Manage = "support.manage";
    public string Permission => Manage;
}

public enum TicketAction { Open, Reply, Note, Archive }
public sealed record ThreadCommand(Guid ActorUserId, Guid Id, TicketAction Action, string? Text = null,
    bool? Archived = null, Guid[]? AttachmentIds = null) : ICommand<Result<AdminTicketDto>>, IAdminRequest
{
    public string Permission => InboxQuery.Manage;
}

public sealed class InboxValidator : AbstractValidator<InboxQuery>
{
    public InboxValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Page).InclusiveBetween(1, 1000000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Role).Must(x => x is null or "CUSTOMER" or "RESTAURANT" or "COURIER");
        RuleFor(x => x.Status).Must(x => x is null or "SUBMITTED" or "IN_REVIEW" or "ANSWERED");
        RuleFor(x => x.ReasonCode).MaximumLength(40);
        RuleFor(x => x.Q).MaximumLength(40);
    }
}

public sealed class ThreadValidator : AbstractValidator<ThreadCommand>
{
    public ThreadValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Action).IsInEnum();
        RuleFor(x => x.Text).NotEmpty().MaximumLength(2000).When(x => x.Action == TicketAction.Reply);
        RuleFor(x => x.Text).NotEmpty().MaximumLength(1000).When(x => x.Action == TicketAction.Note);
        RuleFor(x => x.Archived).NotNull().When(x => x.Action == TicketAction.Archive);
        RuleFor(x => x.AttachmentIds).Must(TicketAttachments.Distinct);
    }
}

public interface IAdminInbox
{
    Task<(int Total, List<TicketActivity> Items)> ListAsync(InboxQuery request, Guid? cityId, CancellationToken ct);
    Task<Ticket?> FindAsync(Guid id, Guid? cityId, CancellationToken ct);
    Task<bool> ExistsAsync(Guid id, CancellationToken ct);
}

public sealed class AdminRequesterNames(ICustomerNames customers, IRestaurantCatalog restaurants, ICourierDirectory couriers)
{
    public async Task<string> GetAsync(Ticket ticket, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        return ticket.Role switch
        {
            "CUSTOMER" => await customers.ReviewerNameAsync(ticket.OwnerId, ct),
            "RESTAURANT" when await restaurants.RestaurantOfManagerAsync(ticket.OwnerId, ct) is { } id
                => (await restaurants.OrderInfoAsync(id, ct))?.Name ?? string.Empty,
            "COURIER" => (await couriers.CardAsync(ticket.OwnerId, ct))?.Name ?? string.Empty,
            _ => string.Empty,
        };
    }
}

internal static class AdminMapping
{
    public static AdminTicketDto Map(Ticket ticket, DateTimeOffset updatedAt, SupportOptions settings)
    {
        var label = settings.Reasons.GetValueOrDefault(ticket.Role)?.FirstOrDefault(reason => reason.Code == ticket.ReasonCode)?.Label;
        return new(ticket.Id, ticket.Id.ToString("N"), ticket.Role, string.Empty, ticket.OrderId, ticket.OrderNumber, ticket.ReasonCode,
            TicketMapping.Status(ticket), TicketMapping.Priority(ticket), ticket.IsArchived, ticket.CreatedAt, updatedAt, ticket.CityId,
            label ?? ticket.ReasonCode);
    }
}

public sealed class InboxHandler(IAdminCityScope scope, IAdminInbox inbox, ISupportSettings settings, AdminRequesterNames names)
    : IQueryHandler<InboxQuery, Result<InboxPage>>
{
    public async ValueTask<Result<InboxPage>> Handle(InboxQuery request, CancellationToken cancellationToken)
    {
        var access = await scope.GetAsync(request.ActorUserId, cancellationToken);
        if (access is null) return CommonErrors.Forbidden;
        var search = request.Q is null ? null : PersianText.NormalizeDigits(request.Q.Trim());
        var rows = await inbox.ListAsync(request with { Q = search }, access.CityId ?? request.CityId, cancellationToken);
        var options = await settings.ReadAsync(cancellationToken);
        var items = new List<AdminTicketDto>(rows.Items.Count);
        var requesterNames = new Dictionary<Owner, string>();
        foreach (var row in rows.Items)
        {
            var owner = new Owner(row.Ticket.OwnerId, row.Ticket.Role);
            if (!requesterNames.TryGetValue(owner, out var name))
            {
                name = await names.GetAsync(row.Ticket, cancellationToken);
                requesterNames.Add(owner, name);
            }
            items.Add(AdminMapping.Map(row.Ticket, row.UpdatedAt, options) with { RequesterName = name });
        }
        return new InboxPage(request.Page, request.PageSize, rows.Total, items);
    }
}

public sealed class ThreadHandler(IAdminCityScope scope, IAdminInbox inbox, ISupportStore store, TimeProvider clock,
    TicketAttachments files, ISupportSettings settings, IOrderPaymentView payments, IOrderDispatchInfo dispatch, AdminRequesterNames names)
    : ICommandHandler<ThreadCommand, Result<AdminTicketDto>>
{
    private static readonly Error ForbiddenCity = new("FORBIDDEN_CITY", "The ticket is outside your city.", ErrorKind.Forbidden);

    public async ValueTask<Result<AdminTicketDto>> Handle(ThreadCommand request, CancellationToken cancellationToken)
    {
        var access = await scope.GetAsync(request.ActorUserId, cancellationToken);
        if (access is null) return CommonErrors.Forbidden;
        var ticket = await inbox.FindAsync(request.Id, access.CityId, cancellationToken);
        if (ticket is null)
        {
            return access.CityId is not null && await inbox.ExistsAsync(request.Id, cancellationToken)
                ? ForbiddenCity : CommonErrors.NotFound;
        }
        if (!access.Allows(ticket.CityId)) return ForbiddenCity;
        switch (request.Action)
        {
            case TicketAction.Open: ticket.Open(); break;
            case TicketAction.Archive: ticket.SetArchived(request.Archived!.Value); break;
            case TicketAction.Reply:
            case TicketAction.Note:
                ticket.AddAdminMessage(request.Text!, request.Action == TicketAction.Note, clock.GetUtcNow());
                break;
            default: return CommonErrors.BadRequest;
        }
        if (request.Action == TicketAction.Reply)
        {
            var bound = await files.BindAsync(ticket.Messages[^1], request.ActorUserId, request.AttachmentIds, cancellationToken);
            if (bound.IsFailure) return bound.Error;
        }
        await store.SaveAsync(ticket, false, cancellationToken);
        var options = await settings.ReadAsync(cancellationToken);
        var updatedAt = ticket.Messages.Select(message => message.CreatedAt).DefaultIfEmpty(ticket.CreatedAt).Max();
        var dto = AdminMapping.Map(ticket, updatedAt, options);
        if (request.Action is TicketAction.Note or TicketAction.Archive) return dto;

        var messages = ticket.Messages.OrderBy(message => message.CreatedAt).ThenBy(message => message.Id)
            .Select(message => new MessageDto(message.Id, message.Author == "me" ? "requester" : message.Author,
                message.Text, message.CreatedAt)).ToArray();
        return dto with
        {
            RequesterName = await names.GetAsync(ticket, cancellationToken),
            Messages = await files.PopulateAsync(ticket, messages, cancellationToken),
            Order = await OrderAsync(ticket, access, cancellationToken),
        };
    }

    private async Task<AdminTicketOrder?> OrderAsync(Ticket ticket, AdminCityScope access, CancellationToken ct)
    {
        if (ticket.OrderId is not { } id) return null;
        var payment = (await payments.GetAsync([id], ct)).SingleOrDefault();
        if (payment is null || !access.Allows(payment.CityId) || await dispatch.GetAsync(id, ct) is not { } order)
            return null;

        var pickup = order.Fulfillment == "pickup";
        return new(order.Number, payment.Status, pickup ? "PICKUP" : "DELIVERY", pickup ? null : order.CourierMode switch
        {
            "loghmechi" => "LOGHMECHI",
            "own" => "RESTAURANT",
            _ => null,
        }, order.CashOrder ? "cash" : "online", payment.PaymentStatus, payment.Total, order.RestaurantName);
    }
}
