using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Support.Domain;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Support.Application;

public sealed record AttachmentDto(Guid Id, Uri Url, string Mime, long Bytes);

public sealed class TicketAttachments(IUploadQuery uploads, ISupportSettings settings)
{
    public static bool Distinct(Guid[]? ids) => ids is null || (ids.Length <= 10 && !ids.Contains(Guid.Empty) && ids.Distinct().Count() == ids.Length);

    public async Task<Result> BindAsync(TicketMessage message, Guid owner, Guid[]? ids, CancellationToken ct)
    {
        if (ids is not { Length: > 0 }) return Result.Success();
        var rules = (await settings.ReadAsync(ct)).Attachments;
        var invalid = new Error("ATTACHMENT_INVALID", "Invalid ticket attachment.", ErrorKind.Validation);
        if (!Distinct(ids) || ids.Length > rules.MaxCount) return invalid;
        foreach (var id in ids)
        {
            var upload = await uploads.GetOwnedAsync(id, owner, ct);
            if (upload is not { ForTicket: true } || upload.Bytes > rules.MaxBytes || !rules.Types.Contains(upload.ContentType))
                return invalid;
        }
        message.AttachmentOwnerId = owner;
        message.AttachmentIds = ids;
        return Result.Success();
    }

    public async Task<IReadOnlyList<MessageDto>> PopulateAsync(Ticket ticket, IReadOnlyList<MessageDto> messages, CancellationToken ct)
    {
        var byId = ticket.Messages.ToDictionary(x => x.Id);
        var result = new List<MessageDto>(messages.Count);
        foreach (var dto in messages)
        {
            var source = byId[dto.Id];
            var files = new List<AttachmentDto>();
            if (source.AttachmentOwnerId is { } owner)
            {
                foreach (var id in source.AttachmentIds)
                {
                    var upload = await uploads.GetOwnedAsync(id, owner, ct);
                    if (upload is { ForTicket: true } && await uploads.SignedUrlAsync(id, owner, ct) is { } url)
                        files.Add(new(id, url, upload.ContentType, upload.Bytes));
                }
            }
            result.Add(dto with { Attachments = files });
        }
        return result;
    }

    public async Task<TicketDto> DetailAsync(Ticket ticket, CancellationToken ct)
    {
        var dto = TicketMapping.Map(ticket);
        return dto with { Messages = await PopulateAsync(ticket, dto.Messages, ct) };
    }
}
