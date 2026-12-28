namespace Dokoon.Modules.Geo.Contracts;

/// <summary>Public support number override of an active city, or null when the global number applies.</summary>
public interface ICitySupportPhoneReader
{
    Task<string?> GetSupportPhoneAsync(Guid cityId, CancellationToken ct);
}
