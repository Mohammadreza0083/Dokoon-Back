using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Support.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Support.Application;

public sealed record AdminTicketDto(Guid Id, string Number, string RequesterRole, string RequesterName,
    Guid? OrderId, string? OrderNumber, string ReasonCode, string Status, string Priority, bool Archived,
    DateTimeOffset CreatedAt, IReadOnlyList<MessageDto> Messages);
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
    Task<(int Total, List<Ticket> Items)> ListAsync(InboxQuery request, Guid? cityId, CancellationToken ct);
    Task<Ticket?> FindAsync(Guid id, Guid? cityId, CancellationToken ct);
}

internal static class AdminMapping
{
    public static AdminTicketDto Map(Ticket ticket)
    {
        var row = TicketMapping.Map(ticket);
        return new(row.Id, row.Number, row.RequesterRole, string.Empty, row.OrderId, ticket.OrderNumber, row.ReasonCode,
            row.Status, row.Priority, ticket.IsArchived, row.CreatedAt, ticket.Messages.OrderBy(m => m.CreatedAt)
                .ThenBy(m => m.Id).Select(m => new MessageDto(m.Id, m.Author == "me" ? "requester" : m.Author, m.Text, m.CreatedAt)).ToArray());
    }
}

public sealed class InboxHandler(IAdminCityScope scope, IAdminInbox inbox) : IQueryHandler<InboxQuery, Result<InboxPage>>
{
    public async ValueTask<Result<InboxPage>> Handle(InboxQuery request, CancellationToken cancellationToken)
    {
        var access = await scope.GetAsync(request.ActorUserId, cancellationToken);
        if (access is null || (request.CityId.HasValue && !access.Allows(request.CityId))) return CommonErrors.Forbidden;
        var rows = await inbox.ListAsync(request, access.CityId ?? request.CityId, cancellationToken);
        return new InboxPage(request.Page, request.PageSize, rows.Total, rows.Items.Select(AdminMapping.Map).ToArray());
    }
}

public sealed class ThreadHandler(IAdminCityScope scope, IAdminInbox inbox, ISupportStore store, TimeProvider clock, TicketAttachments files)
    : ICommandHandler<ThreadCommand, Result<AdminTicketDto>>
{
    public async ValueTask<Result<AdminTicketDto>> Handle(ThreadCommand request, CancellationToken cancellationToken)
    {
        var access = await scope.GetAsync(request.ActorUserId, cancellationToken);
        if (access is null) return CommonErrors.Forbidden;
        var ticket = await inbox.FindAsync(request.Id, access.CityId, cancellationToken);
        if (ticket is null || !access.Allows(ticket.CityId)) return CommonErrors.NotFound;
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
        var dto = AdminMapping.Map(ticket);
        return dto with { Messages = await files.PopulateAsync(ticket, dto.Messages, cancellationToken) };
    }
}
