using Dokoon.SharedKernel;

namespace Dokoon.BuildingBlocks.Web.Observability;

public static class SensitiveData
{
    public const string Redacted = "***";

    /// <summary>Keeps enough of a mobile number to correlate support cases; anything else is hidden.</summary>
    public static string MaskPhone(string? value)
    {
        var phone = PhoneNumber.Create(value);
        return phone.IsSuccess ? phone.Value.ToString() : Redacted;
    }
}
