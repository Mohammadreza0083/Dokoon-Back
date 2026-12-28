using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Content.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Content.Application.Admin;

public sealed record GeneralSettingsMetadata(string Brand, string SettlementHolder, string SettlementShebaMasked)
{
    internal static readonly GeneralSettingsMetadata Unconfigured = new("\u0644\u0642\u0645\u0647\u200C\u0686\u06CC", string.Empty, string.Empty);
}

public sealed record GeneralSettingsAudit(GeneralSettingsMetadata Metadata, string MinVersion,
    string? TermsVersion, string? PrivacyVersion, string? PartnerTermsVersion);

public interface IAdminGeneralSettingsStore
{
    Task<GeneralSettingsMetadata?> ReadAsync(CancellationToken ct);
    void Append(GeneralSettingsAudit before, GeneralSettingsAudit after, Guid actorUserId, DateTimeOffset at,
        string reason, string? ip);
}

public sealed record AdminGeneralSettings(string Brand, string MinVersion, string Terms, string Privacy, string PartnerTerms,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PartnerTermsVersion,
    string SettlementHolder, string SettlementShebaMasked);

public sealed record GeneralSettingsInput(string? Brand, string? MinVersion, string? Terms, string? Privacy,
    string? PartnerTerms, string? SettlementHolder, string? SettlementSheba, string? Reason, string? Password)
{
    public override string ToString() => nameof(GeneralSettingsInput);
}

public sealed record ReadAdminGeneralSettings(Guid ActorUserId) : IQuery<Result<AdminGeneralSettings>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
}

public sealed record CheckAdminGeneralSettingsScope(Guid ActorUserId) : IQuery<Result<string>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
}

public sealed record SaveAdminGeneralSettings(Guid ActorUserId, GeneralSettingsInput Input, string? RemoteIpAddress)
    : ICommand<Result<AdminGeneralSettings>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
}

public sealed class ReadAdminGeneralSettingsValidator : AbstractValidator<ReadAdminGeneralSettings>
{
    public ReadAdminGeneralSettingsValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class CheckAdminGeneralSettingsScopeValidator : AbstractValidator<CheckAdminGeneralSettingsScope>
{
    public CheckAdminGeneralSettingsScopeValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class SaveAdminGeneralSettingsValidator : AbstractValidator<SaveAdminGeneralSettings>
{
    public SaveAdminGeneralSettingsValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Input.Brand).Must(brand => brand?.Trim().Length is >= 1 and <= 40);
        RuleFor(command => command.Input.MinVersion).NotEmpty().Matches(@"\A[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}\z");
        RuleFor(command => command.Input.Terms).NotNull().MaximumLength(20_000);
        RuleFor(command => command.Input.Privacy).NotNull().MaximumLength(20_000);
        RuleFor(command => command.Input.PartnerTerms).MaximumLength(IPartnerTerms.MaxBodyLength);
        RuleFor(command => command.Input.SettlementHolder).Must(holder => holder?.Trim().Length is >= 1 and <= 80);
        RuleFor(command => command.Input.SettlementSheba).Must(value => value is null || IsCanonicalSheba(value))
            .WithMessage("The settlement Sheba is invalid.");
        RuleFor(command => command.Input.Reason).Must(reason => reason?.Trim().Length is >= 10 and <= 500);
        RuleFor(command => command.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(command => command.RemoteIpAddress).MaximumLength(64);
    }

    private static bool IsCanonicalSheba(string value) => value.Length == 26 && value.StartsWith("IR", StringComparison.Ordinal)
        && value[2..].All(char.IsAsciiDigit) && Sheba.Create(value).IsSuccess;
}

public sealed class AdminGeneralSettingsHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation,
    IAdminContentStore content, IContentReadStore reads, IAppConfigDefaults defaults, IAdminGeneralSettingsStore settings, TimeProvider clock)
    : IQueryHandler<ReadAdminGeneralSettings, Result<AdminGeneralSettings>>,
        IQueryHandler<CheckAdminGeneralSettingsScope, Result<string>>,
        ICommandHandler<SaveAdminGeneralSettings, Result<AdminGeneralSettings>>
{
    private static readonly Error ForbiddenRole = new("FORBIDDEN_ROLE",
        "Only a global administrator can manage general settings.", ErrorKind.Forbidden);

    public async ValueTask<Result<string>> Handle(CheckAdminGeneralSettingsScope query, CancellationToken cancellationToken)
        => await IsGlobalAsync(query.ActorUserId, cancellationToken) ? "global" : ForbiddenRole;

    public async ValueTask<Result<AdminGeneralSettings>> Handle(ReadAdminGeneralSettings query, CancellationToken cancellationToken)
    {
        if (!await IsGlobalAsync(query.ActorUserId, cancellationToken))
        {
            return ForbiddenRole;
        }

        var metadata = await ReadMetadataAsync(cancellationToken);
        var config = await reads.GetAppConfigAsync(cancellationToken) ?? defaults.Defaults;
        var legal = await ReadLegalAsync(cancellationToken);
        return ToDto(metadata, config.MinVersion, legal);
    }

    public async ValueTask<Result<AdminGeneralSettings>> Handle(SaveAdminGeneralSettings command, CancellationToken cancellationToken)
    {
        if (!await IsGlobalAsync(command.ActorUserId, cancellationToken))
        {
            return ForbiddenRole;
        }

        var input = command.Input;
        var verified = await confirmation.VerifyAsync(command.ActorUserId, input.Password!, cancellationToken);
        if (verified.IsFailure)
        {
            return verified.Error;
        }

        // Serialize with app-config and legal-page writers. The metadata revision and real public changes commit together.
        await content.LockAsync(cancellationToken);
        var previous = await ReadMetadataAsync(cancellationToken);
        var priorLegal = await ReadLegalAsync(cancellationToken);
        var config = await content.AppConfigAsync(cancellationToken);
        var previousMinimum = config?.MinVersion ?? defaults.Defaults.MinVersion;
        var before = Snapshot(previous, previousMinimum, priorLegal);
        var now = clock.GetUtcNow();

        SaveMinimum(config, input.MinVersion!);
        var terms = await PublishAsync(ContentKey.Terms, "\u0642\u0648\u0627\u0646\u06CC\u0646 \u0648 \u0645\u0642\u0631\u0631\u0627\u062A",
            input.Terms!.Trim(), priorLegal.Terms, now, cancellationToken);
        var privacy = await PublishAsync(ContentKey.Privacy, "\u062D\u0631\u06CC\u0645 \u062E\u0635\u0648\u0635\u06CC",
            input.Privacy!.Trim(), priorLegal.Privacy, now, cancellationToken);
        var partner = string.IsNullOrWhiteSpace(input.PartnerTerms)
            ? priorLegal.PartnerTerms
            : await PublishAsync(ContentKey.PartnerTerms, "\u0642\u0648\u0627\u0646\u06CC\u0646 \u0647\u0645\u06A9\u0627\u0631\u06CC \u0631\u0633\u062A\u0648\u0631\u0627\u0646\u200C\u0647\u0627",
                input.PartnerTerms.Trim(), priorLegal.PartnerTerms, now, cancellationToken);
        var legal = new LegalPages(terms, privacy, partner);

        var masked = input.SettlementSheba is { } sheba ? Sheba.Create(sheba).Value.Masked : previous.SettlementShebaMasked;
        var metadata = new GeneralSettingsMetadata(input.Brand!.Trim(), input.SettlementHolder!.Trim(), masked);
        var reason = input.Reason!.Trim();
        if (input.SettlementSheba is { } suppliedSheba)
        {
            reason = reason.Replace(suppliedSheba, "[masked]", StringComparison.Ordinal);
        }

        settings.Append(before, Snapshot(metadata, input.MinVersion!, legal), command.ActorUserId, now, reason, command.RemoteIpAddress);
        return ToDto(metadata, input.MinVersion!, legal);
    }

    private async Task<bool> IsGlobalAsync(Guid actorUserId, CancellationToken ct)
        => await scopes.GetAsync(actorUserId, ct) is { CityId: null };

    private async Task<GeneralSettingsMetadata> ReadMetadataAsync(CancellationToken ct)
        => await settings.ReadAsync(ct) ?? GeneralSettingsMetadata.Unconfigured;

    private async Task<LegalPages> ReadLegalAsync(CancellationToken ct)
        => new(await reads.GetPublishedPageAsync(ContentKey.Terms, ct),
            await reads.GetPublishedPageAsync(ContentKey.Privacy, ct),
            await reads.GetPublishedPageAsync(ContentKey.PartnerTerms, ct));

    private void SaveMinimum(AppConfig? config, string minimum)
    {
        if (config is null)
        {
            var current = defaults.Defaults;
            content.Add(AppConfig.Create(minimum, current.Maintenance, current.Maps, current.DefaultMap, current.Features));
        }
        else if (!string.Equals(config.MinVersion, minimum, StringComparison.Ordinal))
        {
            config.Update(minimum, config.Maintenance, config.Maps, config.DefaultMap, config.Features);
        }
    }

    private async Task<PageView?> PublishAsync(ContentKey key, string defaultTitle, string body, PageView? current,
        DateTimeOffset now, CancellationToken ct)
    {
        if (string.Equals(body.ReplaceLineEndings("\n"), current?.Body.ReplaceLineEndings("\n") ?? string.Empty,
            StringComparison.Ordinal))
        {
            return current;
        }

        var versions = await content.PagesAsync(key, ct);
        foreach (var page in versions.Where(page => page.IsPublished))
        {
            page.Unpublish();
        }

        if (body.Length == 0)
        {
            return null;
        }

        var title = current?.Title ?? (versions.Count > 0 ? versions[0].Title : defaultTitle);
        var next = ContentPage.Draft(key, title,
            body, Ids.New().ToString("N"));
        next.Publish(now);
        content.Add(next);
        return new PageView(next.Title, next.Body, next.Version);
    }

    private static GeneralSettingsAudit Snapshot(GeneralSettingsMetadata metadata, string minVersion, LegalPages pages)
        => new(metadata, minVersion, pages.Terms?.Version, pages.Privacy?.Version, pages.PartnerTerms?.Version);

    private static AdminGeneralSettings ToDto(GeneralSettingsMetadata metadata, string minVersion, LegalPages pages)
        => new(metadata.Brand, minVersion, pages.Terms?.Body ?? string.Empty, pages.Privacy?.Body ?? string.Empty,
            pages.PartnerTerms?.Body ?? string.Empty, pages.PartnerTerms?.Version, metadata.SettlementHolder, metadata.SettlementShebaMasked);

    private sealed record LegalPages(PageView? Terms, PageView? Privacy, PageView? PartnerTerms);
}
