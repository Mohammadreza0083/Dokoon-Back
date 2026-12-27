using Dokoon.Modules.Onboarding.Application.Registration;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Infrastructure.Persistence;

public sealed class RestaurantTermsAcceptance(OnboardingDbContext db) : IRestaurantTermsAcceptance
{
    public Task RecordAsync(Guid managerUserId, string version, DateTimeOffset now, bool atRegistration, CancellationToken ct)
    {
        DateTimeOffset? registrationAt = atRegistration ? now : null;
        return db.Database.ExecuteSqlAsync($"""
            INSERT INTO onboarding.restaurant_terms_acceptances AS acceptance
                (manager_user_id, terms_version, accepted_at, registration_accepted_at)
            VALUES ({managerUserId}, {version}, {now}, {registrationAt})
            ON CONFLICT (manager_user_id, terms_version) DO UPDATE
            SET registration_accepted_at = GREATEST(acceptance.registration_accepted_at, EXCLUDED.registration_accepted_at)
            WHERE EXCLUDED.registration_accepted_at IS NOT NULL
            """, ct);
    }

    public Task<bool> HasAcceptedAsync(Guid managerUserId, string version, CancellationToken ct)
        => db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM onboarding.restaurant_terms_acceptances
                WHERE manager_user_id = {managerUserId} AND terms_version = {version}) AS "Value"
            """).SingleAsync(ct);

    public async Task<string?> RegistrationVersionAsync(Guid managerUserId, CancellationToken ct)
        => await db.Database.SqlQuery<string>($"""
            SELECT terms_version AS "Value" FROM onboarding.restaurant_terms_acceptances
            WHERE manager_user_id = {managerUserId} AND registration_accepted_at IS NOT NULL
            ORDER BY registration_accepted_at DESC LIMIT 1
            """).SingleOrDefaultAsync(ct);
}
