using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public sealed class AdminCourierDocuments(IAdminCourierStore store, IPartnerDocTypes types)
{
    public async Task<IReadOnlyList<AdminCourierDocument>> GetAsync(Guid courierUserId, CancellationToken ct)
    {
        var definitions = (await types.ActiveAsync(PartnerKind.Courier, ct)).ToDictionary(type => type.Id);
        var documents = await store.DocumentsAsync(courierUserId, ct);
        return documents.Where(document => definitions.ContainsKey(document.DocTypeId))
            .Select(document => new AdminCourierDocument(definitions[document.DocTypeId].Key,
                definitions[document.DocTypeId].Label, document.ExpiresAt)).ToArray();
    }
}
