using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public interface IAdminCourierReviewStore
{
    Task<(IReadOnlyList<Domain.Courier> Items, int Total)> PendingPageAsync(Guid? cityId, int skip, int take, CancellationToken ct);
    Task<Domain.Courier?> PendingAsync(Guid id, Guid? cityId, CancellationToken ct);
    Task<(int Total, IReadOnlyList<Domain.Courier> Rows)> RegistrationPageAsync(Guid? cityId, CourierStatus status,
        string? search, int skip, int take, CancellationToken ct);
    Task<Domain.Courier?> FindRegistrationAsync(Guid id, Guid? cityId, bool tracked, CancellationToken ct);
    Task<PartnerDocument?> DocumentAsync(Guid userId, Guid documentId, CancellationToken ct);
    Task<bool> FleetManagerExistsAsync(Guid managerUserId, CancellationToken ct);
    Task<Fleet?> FindFleetAsync(Guid id, Guid? cityId, CancellationToken ct);
    Task<IReadOnlyList<Fleet>> FleetPageAsync(Guid? cityId, CursorPosition? cursor, int take, CancellationToken ct);
    Task<IReadOnlyList<ExpiringCourierDocumentRow>> DocumentExpirationPageAsync(Guid? cityId, DateOnly today, DateOnly through,
        CursorPosition? cursor, int take, CancellationToken ct);
    void AddFleet(Fleet fleet);
}
