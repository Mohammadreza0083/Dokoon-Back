using Dokoon.SharedKernel;

namespace Dokoon.Modules.Support.Domain;

public sealed record TicketMessage(Guid Id, Guid TicketId, string Author, string Text, DateTimeOffset CreatedAt)
{
    public Guid? AttachmentOwnerId { get; set; }
    public Guid[] AttachmentIds { get; set; } = [];
}
public sealed record CourierConsent(Guid CourierId, bool Performance, bool Analytics, DateTimeOffset UpdatedAt);
public sealed record PartnerRequest(Guid Id, string Kind, string Name, string Phone, string CityId, string Detail, string Area, DateTimeOffset CreatedAt);
