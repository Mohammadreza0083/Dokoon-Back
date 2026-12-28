// TDD skeleton (E8)
namespace Dokoon.Modules.Identity.Contracts;

public interface IAdminAuditLog
{
    Task WriteAsync(Guid adminUserId, string action, string subjectId, CancellationToken ct);
    /// <summary>True for an intervening admin status transition or an account that no longer resolves.</summary>
    Task<bool> HasAdminStatusChangedSinceAsync(Guid adminUserId, DateTimeOffset since, CancellationToken ct);
    Task WriteExportServedAsync(Guid adminUserId, string list, Guid? cityId, int rows, string? remoteIp, CancellationToken ct);
    Task WriteCitySettingsAsync(Guid adminUserId, Guid cityId, AdminCitySettingsAudit change, CancellationToken ct);
}

public sealed record AdminCitySettingsAuditSnapshot(string Name, bool Active, double Lat, double Lng, double? RadiusKm,
    string? Hours, bool HasSupportPhoneOverride);
public sealed record AdminCitySettingsAudit(AdminCitySettingsAuditSnapshot? Before, AdminCitySettingsAuditSnapshot After);
