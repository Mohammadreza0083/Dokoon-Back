using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Support.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Support.Application;

public sealed record Owner(Guid UserId, string Role);
public sealed record MessageDto(Guid Id, string Author, string Text, DateTimeOffset CreatedAt);
public sealed record TicketDto(Guid Id, string Number, string RequesterRole, Guid? OrderId, string ReasonCode,
    string Status, string Priority, DateTimeOffset CreatedAt, IReadOnlyList<MessageDto> Messages);
public sealed record TicketActivity(Ticket Ticket, DateTimeOffset UpdatedAt);
public sealed record TicketPage(IReadOnlyList<TicketDto> Items, string? NextCursor);
public sealed record SendMessageCommand(Owner Owner, Guid Id, string Text, Guid[]? AttachmentIds = null) : ICommand<Result<TicketDto>>;
public sealed record CreateTicketCommand(Owner Owner, string ReasonCode, string Text, Guid? OrderId, Guid[]? AttachmentIds = null) : ICommand<Result<TicketDto>>;
public sealed record GetTicketQuery(Owner Owner, Guid Id) : IQuery<Result<TicketDto>>;
public sealed record ListTicketsQuery(Owner Owner, string? Cursor) : IQuery<Result<TicketPage>>;

public interface ISupportStore
{
    Task<Ticket?> FindAsync(Owner owner, Guid id, CancellationToken ct);
    Task<List<TicketActivity>> ListAsync(Owner owner, CursorPosition? before, CancellationToken ct);
    Task SaveAsync(Ticket ticket, bool create, CancellationToken ct);
    Task SetConsentAsync(CourierConsent consent, CancellationToken ct);
    Task<bool> ApplyAsync(PartnerRequest request, CancellationToken ct);
}

public sealed class OwnerValidator : AbstractValidator<Owner>
{
    public OwnerValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Role).Must(x => x is "CUSTOMER" or "RESTAURANT" or "COURIER");
    }
}

public sealed class SendMessageValidator : AbstractValidator<SendMessageCommand>
{
    public SendMessageValidator()
    {
        RuleFor(x => x.Owner).NotNull().SetValidator(new OwnerValidator());
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.AttachmentIds).Empty();
        RuleFor(x => x.Text).NotEmpty().MaximumLength(1000);
    }
}

public sealed class CreateTicketValidator : AbstractValidator<CreateTicketCommand>
{
    public CreateTicketValidator()
    {
        RuleFor(x => x.Owner).NotNull().SetValidator(new OwnerValidator());
        RuleFor(x => x.ReasonCode).NotEmpty().MaximumLength(40)
            .Must((x, code) => x.Owner is not null && Reasons.For(x.Owner.Role).Any(r => r.Code == code && (!r.OrderRequired || x.OrderId.HasValue)));
        RuleFor(x => x.AttachmentIds).Empty();
        RuleFor(x => x.Text).NotEmpty().MaximumLength(1000);
    }
}

public sealed class GetTicketValidator : AbstractValidator<GetTicketQuery>
{
    public GetTicketValidator()
    {
        RuleFor(x => x.Owner).NotNull().SetValidator(new OwnerValidator());
        RuleFor(x => x.Id).NotEmpty();
    }
}

public sealed class ListTicketsValidator : AbstractValidator<ListTicketsQuery>
{
    public ListTicketsValidator()
    {
        RuleFor(x => x.Owner).NotNull().SetValidator(new OwnerValidator());
        RuleFor(x => x.Cursor).Must(x => x is null || CursorCodec.TryDecode(x, out _));
    }
}

internal static class TicketMapping
{
    public static TicketDto Map(Ticket row) => new(row.Id, row.Id.ToString("N"), row.Role, row.OrderId, row.ReasonCode,
        row.Status switch { TicketStatus.Submitted => "SUBMITTED", TicketStatus.Answered => "ANSWERED", _ => "IN_REVIEW" },
        row.ActiveOrder ? "ACTIVE_ORDER" : "NORMAL", row.CreatedAt, row.Messages.OrderBy(m => m.CreatedAt).ThenBy(m => m.Id)
            .Select(m => new MessageDto(m.Id, m.Author, m.Text, m.CreatedAt)).ToArray());
}

public sealed class ListTicketsHandler(ISupportStore store) : IQueryHandler<ListTicketsQuery, Result<TicketPage>>
{
    public async ValueTask<Result<TicketPage>> Handle(ListTicketsQuery request, CancellationToken cancellationToken)
    {
        var rows = await store.ListAsync(request.Owner, CursorCodec.TryDecode(request.Cursor, out var position) ? position : null, cancellationToken);
        var next = rows.Count > 20 ? CursorCodec.Encode(new(rows[19].UpdatedAt, rows[19].Ticket.Id)) : null;
        return new TicketPage(rows.Take(20).Select(x => TicketMapping.Map(x.Ticket)).ToArray(), next);
    }
}

public sealed class GetTicketHandler(ISupportStore store) : IQueryHandler<GetTicketQuery, Result<TicketDto>>
{
    public async ValueTask<Result<TicketDto>> Handle(GetTicketQuery request, CancellationToken cancellationToken)
    {
        var ticket = await store.FindAsync(request.Owner, request.Id, cancellationToken);
        return ticket is null ? CommonErrors.NotFound : TicketMapping.Map(ticket);
    }
}

public sealed class SendMessageHandler(ISupportStore store, TimeProvider clock) : ICommandHandler<SendMessageCommand, Result<TicketDto>>
{
    public async ValueTask<Result<TicketDto>> Handle(SendMessageCommand request, CancellationToken cancellationToken)
    {
        var ticket = await store.FindAsync(request.Owner, request.Id, cancellationToken);
        if (ticket is null) return CommonErrors.NotFound;
        ticket.Messages.Add(new(Ids.New(), ticket.Id, "me", request.Text, clock.GetUtcNow()));
        ticket.FollowUp();
        await store.SaveAsync(ticket, false, cancellationToken);
        return TicketMapping.Map(ticket);
    }
}

public sealed class CreateTicketHandler(ISupportStore store, TimeProvider clock, IOrderPaymentView orders,
    IRestaurantCatalog catalog, IOrderDispatchInfo dispatch, ICourierOrderAccess courier) : ICommandHandler<CreateTicketCommand, Result<TicketDto>>
{
    public async ValueTask<Result<TicketDto>> Handle(CreateTicketCommand request, CancellationToken cancellationToken)
    {
        var active = false;
        if (request.OrderId is { } orderId)
        {
            var order = (await orders.GetAsync([orderId], cancellationToken)).SingleOrDefault();
            if (order is null) return CommonErrors.NotFound;
            var owned = request.Owner.Role switch
            {
                "CUSTOMER" => order.CustomerUserId == request.Owner.UserId,
                "RESTAURANT" => await catalog.RestaurantOfManagerAsync(request.Owner.UserId, cancellationToken) is { } restaurantId
                    && (await dispatch.GetAsync(orderId, cancellationToken))?.RestaurantId == restaurantId,
                "COURIER" => await courier.OwnsAsync(orderId, request.Owner.UserId, cancellationToken),
                _ => false,
            };
            if (!owned) return CommonErrors.NotFound;
            active = order.Status is not ("DELIVERED" or "CANCELED_BY_CUSTOMER" or "PAYMENT_FAILED" or "REJECTED" or "EXPIRED");
        }
        var ticket = new Ticket { ActiveOrder = active, OrderId = request.OrderId, OwnerId = request.Owner.UserId, Role = request.Owner.Role, ReasonCode = request.ReasonCode, CreatedAt = clock.GetUtcNow() };
        ticket.Messages.Add(new(Ids.New(), ticket.Id, "me", request.Text, ticket.CreatedAt));
        await store.SaveAsync(ticket, true, cancellationToken);
        return TicketMapping.Map(ticket);
    }
}
