using Dokoon.Modules.Finance.Contracts;

namespace Dokoon.Modules.Catalog.Application;

internal static class OwnCourierLimitValidation
{
    internal static Dictionary<string, string[]> AboveLimits(OwnCourierLimits limits, long? fee, double? radiusKm)
    {
        var fields = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (fee > limits.MaxFee)
        {
            fields["ownCourierFee"] = ["The fee is above the platform limit."];
        }

        if (radiusKm > limits.MaxRadiusKm)
        {
            fields["ownCourierRadiusKm"] = ["The radius is above the platform limit."];
        }

        return fields;
    }
}
