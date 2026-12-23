using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Content.Application.Admin;

public static class ContentAdminPolicy
{
    public const string Manage = "content.manage";
}

public interface IAdminContentStore
{
    Task LockAsync(CancellationToken ct);
    Task<AppConfig?> AppConfigAsync(CancellationToken ct);
    Task<IReadOnlyList<ContentPage>> PagesAsync(ContentKey key, CancellationToken ct);
    Task<IReadOnlyList<FaqView>> FaqsAsync(CancellationToken ct);
    Task ReplaceFaqsAsync(IReadOnlyList<Faq> list, CancellationToken ct);
    void Add(AppConfig config);
    void Add(ContentPage page);
}

public sealed record AdminAppConfig(string? MinVersion, bool? Maintenance, IReadOnlyList<string>? Maps, string? DefaultMap,
    IReadOnlyDictionary<string, bool>? Features);
public sealed record AdminContentPage(string? Title, string? Body, bool? Published);
public sealed record AdminFaqList(IReadOnlyList<FaqView>? Items);

public sealed record ReadAdminAppConfigQuery(Guid ActorUserId) : IQuery<Result<AdminAppConfig>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
}

public sealed record ReplaceAdminAppConfigCommand(Guid ActorUserId, AdminAppConfig Input)
    : ICommand<Result<AdminAppConfig>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
}

public sealed record ReadAdminContentPageQuery(Guid ActorUserId, string Slug) : IQuery<Result<AdminContentPage>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
}

public sealed record ReplaceAdminContentPageCommand(Guid ActorUserId, string Slug, AdminContentPage Input)
    : ICommand<Result<AdminContentPage>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
}

public sealed record ReadAdminFaqsQuery(Guid ActorUserId) : IQuery<Result<AdminFaqList>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
}

public sealed record ReplaceAdminFaqsCommand(Guid ActorUserId, AdminFaqList Input) : ICommand<Result<AdminFaqList>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
}

public sealed class ReadAdminAppConfigQueryValidator : AbstractValidator<ReadAdminAppConfigQuery>
{
    public ReadAdminAppConfigQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class ReplaceAdminAppConfigCommandValidator : AbstractValidator<ReplaceAdminAppConfigCommand>
{
    public ReplaceAdminAppConfigCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Input.MinVersion).Must(AppConfig.IsVersion);
        RuleFor(command => command.Input.Maintenance).NotNull();
        RuleFor(command => command.Input.Maps).Must(maps => maps is { Count: >= 1 and <= 2 } &&
            maps.All(AppConfig.KnownMaps.Contains) && maps.Distinct(StringComparer.Ordinal).Count() == maps.Count);
        RuleFor(command => command.Input.DefaultMap).Must((command, map) =>
            map is not null && command.Input.Maps?.Contains(map, StringComparer.Ordinal) == true);
        RuleFor(command => command.Input.Features).Must(features => features is { Count: <= 100 } &&
            features.Keys.All(key => key.Length is > 0 and <= AppConfig.MaxFeatureNameLength
                && key.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-')));
    }
}

public sealed class ReadAdminContentPageQueryValidator : AbstractValidator<ReadAdminContentPageQuery>
{
    public ReadAdminContentPageQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Slug).Must(slug => ContentKeys.TryParse(slug, out _));
    }
}

public sealed class ReplaceAdminContentPageCommandValidator : AbstractValidator<ReplaceAdminContentPageCommand>
{
    public ReplaceAdminContentPageCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Slug).Must(slug => ContentKeys.TryParse(slug, out var key) && key != ContentKey.PartnerTerms);
        RuleFor(command => command.Input.Title).NotEmpty().MaximumLength(ContentPage.MaxTitleLength);
        RuleFor(command => command.Input.Body).NotEmpty().MaximumLength(25_000);
        RuleFor(command => command.Input.Published).NotNull();
    }
}

public sealed class ReadAdminFaqsQueryValidator : AbstractValidator<ReadAdminFaqsQuery>
{
    public ReadAdminFaqsQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class ReplaceAdminFaqsCommandValidator : AbstractValidator<ReplaceAdminFaqsCommand>
{
    public ReplaceAdminFaqsCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Input.Items).Must(items => items is { Count: <= 250 } && items.All(item => item is not null));
        RuleForEach(command => command.Input.Items).ChildRules(rules =>
        {
            rules.RuleFor(item => item.Question).NotEmpty().MaximumLength(250);
            rules.RuleFor(item => item.Answer).NotEmpty().MaximumLength(Faq.MaxAnswerLength);
        });
    }
}

public sealed class ContentAdminHandler(IAdminCityScope scopes, IAdminContentStore store, IAppConfigDefaults defaults, TimeProvider clock)
    : IQueryHandler<ReadAdminAppConfigQuery, Result<AdminAppConfig>>,
      ICommandHandler<ReplaceAdminAppConfigCommand, Result<AdminAppConfig>>,
      IQueryHandler<ReadAdminContentPageQuery, Result<AdminContentPage>>,
      ICommandHandler<ReplaceAdminContentPageCommand, Result<AdminContentPage>>,
      IQueryHandler<ReadAdminFaqsQuery, Result<AdminFaqList>>,
      ICommandHandler<ReplaceAdminFaqsCommand, Result<AdminFaqList>>
{
    public async ValueTask<Result<AdminAppConfig>> Handle(ReadAdminAppConfigQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanManageGlobalAsync(query.ActorUserId, cancellationToken))
        {
            return CommonErrors.Forbidden;
        }

        var config = await store.AppConfigAsync(cancellationToken);
        var fallback = defaults.Defaults;
        return config is null
            ? new AdminAppConfig(fallback.MinVersion, fallback.Maintenance, fallback.Maps, fallback.DefaultMap, fallback.Features)
            : ToDto(config);
    }

    public async ValueTask<Result<AdminAppConfig>> Handle(ReplaceAdminAppConfigCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanManageGlobalAsync(command.ActorUserId, cancellationToken))
        {
            return CommonErrors.Forbidden;
        }

        await store.LockAsync(cancellationToken);
        var current = await store.AppConfigAsync(cancellationToken);
        var input = command.Input;
        if (current is null)
        {
            current = AppConfig.Create(input.MinVersion!, input.Maintenance!.Value, input.Maps!, input.DefaultMap!, input.Features!);
            store.Add(current);
        }
        else
        {
            current.Update(input.MinVersion!, input.Maintenance!.Value, input.Maps!, input.DefaultMap!, input.Features!);
        }

        return ToDto(current);
    }

    public async ValueTask<Result<AdminContentPage>> Handle(ReadAdminContentPageQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanManageGlobalAsync(query.ActorUserId, cancellationToken))
        {
            return CommonErrors.Forbidden;
        }

        if (!ContentKeys.TryParse(query.Slug, out var key))
        {
            return ContentErrors.UnknownKey;
        }

        var rows = await store.PagesAsync(key, cancellationToken);
        return rows.Count > 0 ? ToDto(rows[0]) : CommonErrors.NotFound;
    }

    public async ValueTask<Result<AdminContentPage>> Handle(ReplaceAdminContentPageCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanManageGlobalAsync(command.ActorUserId, cancellationToken))
        {
            return CommonErrors.Forbidden;
        }

        if (!ContentKeys.TryParse(command.Slug, out var key) || key == ContentKey.PartnerTerms)
        {
            return ContentErrors.UnknownKey;
        }

        await store.LockAsync(cancellationToken);
        var rows = await store.PagesAsync(key, cancellationToken);
        foreach (var old in rows)
        {
            old.Unpublish();
        }

        var now = clock.GetUtcNow();
        var page = rows.Count == 0 ? null : rows[0];
        var input = command.Input;
        var version = Ids.New().ToString("N");
        if (page is null)
        {
            page = ContentPage.Draft(key, input.Title!, input.Body!, version);
            store.Add(page);
        }
        else
        {
            page.Replace(input.Title!, input.Body!, version);
        }

        if (input.Published == true) page.Publish(now);
        return ToDto(page);
    }

    public async ValueTask<Result<AdminFaqList>> Handle(ReadAdminFaqsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await CanManageGlobalAsync(query.ActorUserId, cancellationToken))
        {
            return CommonErrors.Forbidden;
        }

        return new AdminFaqList(await store.FaqsAsync(cancellationToken));
    }

    public async ValueTask<Result<AdminFaqList>> Handle(ReplaceAdminFaqsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await CanManageGlobalAsync(command.ActorUserId, cancellationToken))
        {
            return CommonErrors.Forbidden;
        }

        await store.LockAsync(cancellationToken);
        var items = command.Input.Items!.Select((item, index) => Faq.Create(item.Question, item.Answer, index)).ToArray();
        await store.ReplaceFaqsAsync(items, cancellationToken);
        return new AdminFaqList(items.Select(item => new FaqView(item.Question, item.Answer)).ToArray());
    }

    private async ValueTask<bool> CanManageGlobalAsync(Guid actor, CancellationToken ct)
        => await scopes.GetAsync(actor, ct) is { CityId: null };

    private static AdminAppConfig ToDto(AppConfig config)
        => new(config.MinVersion, config.Maintenance, config.Maps, config.DefaultMap, config.Features);

    private static AdminContentPage ToDto(ContentPage page)
        => new(page.Title, page.Body, page.IsPublished);
}
