using Dokoon.Modules.Content.Domain;

namespace Dokoon.Modules.Content.Application.Abstractions;

public sealed record AppConfigView(string MinVersion, bool Maintenance, IReadOnlyList<string> Maps, string DefaultMap,
    IReadOnlyDictionary<string, bool> Features, AppConfigUserView? User = null);

/// <summary>Per-caller values the app needs at start-up.</summary>
public sealed record AppConfigUserView(int ActiveOrders);

public sealed record PageView(string Title, string Body, string Version);

public sealed record SupportContactView(string Kind, string Title, string Value);

public sealed record FaqView(string Question, string Answer);

public sealed record SocialView(string Title, string Handle, string Url);

public sealed record SupportInfoView(IReadOnlyList<SupportContactView> Contacts, IReadOnlyList<FaqView> Faqs, IReadOnlyList<SocialView> Socials)
{
    public Contracts.PublicSupportSettings? Settings { get; init; }
}

public sealed record DocTypeView(Guid Id, string Label, string? Hint, bool Required, IReadOnlyList<string> Accept, int MaxMb);

public sealed record RejectReasonView(Guid Id, string Label);

/// <summary>Reads only: active items, by sort order. Entities stay in Infrastructure.</summary>
public interface IContentReadStore
{
    Task<AppConfigView?> GetAppConfigAsync(CancellationToken ct);
    Task<PageView?> GetPublishedPageAsync(ContentKey key, CancellationToken ct);
    Task<SupportInfoView> GetSupportInfoAsync(CancellationToken ct);
    Task<IReadOnlyList<DocTypeView>> ListDocTypesAsync(PartnerAudience audience, CancellationToken ct);
    Task<IReadOnlyList<RejectReasonView>> ListRejectReasonsAsync(CancellationToken ct);
}

/// <summary>What /app/config answers before the admin saves a configuration (from settings "Content:AppConfig").</summary>
public interface IAppConfigDefaults
{
    AppConfigView Defaults { get; }
}
