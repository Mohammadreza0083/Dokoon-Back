using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Support.Application;

namespace Dokoon.Modules.Support.Infrastructure;

public sealed class PublicSupportSettingsReader(ISupportSettings store) : IPublicSupportSettings
{
    public async Task<PublicSupportSettings> GetAsync(CancellationToken ct)
    {
        var options = await store.ReadAsync(ct);
        var hours = options.WorkingHours;
        var rules = options.Attachments;
        return new(options.Phone, hours is null ? null : new PublicWorkingHours(
            hours.Days.Select(day => new PublicDayHours(day.Day,
                day.Ranges.Select(range => new PublicShift(range.From, range.To)).ToArray())).ToArray(),
            hours.Timezone, hours.Holidays), options.ActiveOrderGraceMinutes,
            new PublicAttachmentRules(rules.MaxCount, rules.MaxBytes, rules.Types));
    }
}
