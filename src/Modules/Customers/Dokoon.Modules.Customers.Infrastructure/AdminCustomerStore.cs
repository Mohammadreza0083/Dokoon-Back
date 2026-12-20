using Dokoon.Modules.Customers.Application.Admin;
using Dokoon.Modules.Customers.Contracts;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Customers.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Customers.Infrastructure;

public sealed class AdminCustomerStore(CustomersDbContext db, TimeProvider clock) : IAdminCustomerStore, ICustomerOrderAccess
{
    public async Task<bool> CanPlaceOrderAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        return !await db.Profiles.AnyAsync(profile => profile.Id == userId &&
            (profile.DeletedAt != null || profile.OrderBlocked &&
                (profile.OrderBlockedUntil == null || profile.OrderBlockedUntil > now)), ct);
    }

    public async Task<AdminCustomerSearchResult> SearchAsync(AdminCustomerSearch search, CancellationToken ct)
    {
        var candidates = InCity(db.Profiles.AsNoTracking(), search.CityId).Where(p => p.DeletedAt == null);

        if (search.MobileOwner is { } owner)
        {
            candidates = candidates.Where(p => p.Id == owner);
        }
        else if (!string.IsNullOrEmpty(search.Name))
        {
            var pattern = "%" + search.Name.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            candidates = candidates.Where(p => p.Name != null && EF.Functions.ILike(p.Name, pattern, "\\"));
        }

        if (search.Blocked is { } blocked)
        {
            candidates = candidates.Where(p => (p.OrderBlocked &&
                (p.OrderBlockedUntil == null || p.OrderBlockedUntil > search.Now)) == blocked);
        }

        var total = await candidates.CountAsync(ct);
        var page = await candidates.OrderBy(p => p.Name).ThenBy(p => p.Id).Skip(search.Skip).Take(search.Take).ToListAsync(ct);
        return new AdminCustomerSearchResult(page, total);
    }

    public async Task<CustomerProfile?> GetAsync(Guid customerId, Guid? cityId, bool forUpdate, CancellationToken ct)
    {
        if (forUpdate)
        {
            var locked = cityId is { } city
                ? await db.Profiles.FromSql($"""
                    SELECT * FROM customers.profiles WHERE id = {customerId} AND city_id = {city} AND deleted_at IS NULL FOR UPDATE
                    """).ToListAsync(ct)
                : await db.Profiles.FromSql($"""
                    SELECT * FROM customers.profiles WHERE id = {customerId} AND deleted_at IS NULL FOR UPDATE
                    """).ToListAsync(ct);
            return locked.SingleOrDefault();
        }

        return await InCity(db.Profiles.AsNoTracking(), cityId)
            .SingleOrDefaultAsync(p => p.Id == customerId && p.DeletedAt == null, ct);
    }

    public Task<CustomerAdminAction?> GetDeletionRequestAsync(Guid customerId, CancellationToken ct)
        => db.AdminActions.SingleOrDefaultAsync(a => a.CustomerId == customerId && a.Action == CustomerAdminAction.RequestDeletion, ct);

    public void AddAction(CustomerAdminAction action) => db.AdminActions.Add(action);

    private static IQueryable<CustomerProfile> InCity(IQueryable<CustomerProfile> profiles, Guid? cityId)
        => cityId is { } city ? profiles.Where(p => p.CityId == city) : profiles;
}
