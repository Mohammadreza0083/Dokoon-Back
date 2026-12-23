namespace Dokoon.Modules.Content.Contracts;

public interface IPublicSupportSettings
{
    Task<PublicSupportSettings> GetAsync(CancellationToken ct);
}

public sealed record PublicSupportSettings(string? Phone, PublicWorkingHours? WorkingHours,
    int ActiveOrderGraceMinutes, PublicAttachmentRules Attachments);
public sealed record PublicWorkingHours(PublicDayHours[] Days, string Timezone, DateOnly[] Holidays);
public sealed record PublicDayHours(int Day, PublicShift[] Ranges);
public sealed record PublicShift(string From, string To);
public sealed record PublicAttachmentRules(int MaxCount, int MaxBytes, IReadOnlyList<string> Types);
