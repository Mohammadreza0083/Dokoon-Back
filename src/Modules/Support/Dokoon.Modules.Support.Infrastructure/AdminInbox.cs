using Dokoon.Modules.Support.Application;
using Dokoon.Modules.Support.Domain;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Support.Infrastructure;

public sealed class AdminInbox(SupportDbContext db) : IAdminInbox
{
    private IQueryable<Ticket> Scoped(Guid? cityId) => cityId.HasValue ? db.Tickets.Where(t => t.CityId == cityId) : db.Tickets;

    public Task<Ticket?> FindAsync(Guid id, Guid? cityId, CancellationToken ct)
        => Scoped(cityId).Include(t => t.Messages).SingleOrDefaultAsync(t => t.Id == id, ct);

    public Task<bool> ExistsAsync(Guid id, CancellationToken ct) => db.Tickets.AnyAsync(ticket => ticket.Id == id, ct);

    public async Task<(int Total, List<TicketActivity> Items)> ListAsync(InboxQuery request, Guid? cityId, CancellationToken ct)
    {
        var rows = Scoped(cityId).AsNoTracking().Where(t => t.IsArchived == request.Archived);
        if (request.Role is not null) rows = rows.Where(t => t.Role == request.Role);
        if (request.ReasonCode is not null) rows = rows.Where(t => t.ReasonCode == request.ReasonCode);
        if (request.Status is not null)
        {
            var status = request.Status switch { "SUBMITTED" => TicketStatus.Submitted, "ANSWERED" => TicketStatus.Answered, _ => TicketStatus.InReview };
            rows = rows.Where(t => t.Status == status);
        }
        if (!string.IsNullOrEmpty(request.Q))
        {
            var parsed = Guid.TryParse(request.Q, out var id);
            rows = rows.Where(t => (parsed && t.Id == id) || t.OrderNumber == request.Q);
        }
        var total = await rows.CountAsync(ct);
        var page = await rows.Select(t => new
        {
            Ticket = t,
            UpdatedAt = t.Messages.Max(m => (DateTimeOffset?)m.CreatedAt) ?? t.CreatedAt,
        })
            // A cancel request is urgent until support answers it; a follow-up makes it urgent again.
            .OrderByDescending(row => row.Ticket.Role == "CUSTOMER" && row.Ticket.ReasonCode == Ticket.CancelRequest
                && row.Ticket.Status != TicketStatus.Answered)
            .ThenByDescending(row => row.Ticket.ActiveOrder)
            .ThenByDescending(row => row.UpdatedAt).ThenByDescending(row => row.Ticket.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(row => new TicketActivity(row.Ticket, row.UpdatedAt)).ToListAsync(ct);
        return (total, page);
    }
}
