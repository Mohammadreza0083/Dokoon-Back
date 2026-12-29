using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Content.Application;

public sealed record GetAppConfigQuery(Guid? UserId = null) : IQuery<Result<AppConfigView>>;

public sealed class GetAppConfigQueryHandler(IContentReadStore store, IAppConfigDefaults defaults, IActiveOrders? activeOrders = null)
    : IQueryHandler<GetAppConfigQuery, Result<AppConfigView>>
{
    /// <summary>The saved configuration, or the defaults when none is saved; active orders only for a caller.</summary>
    public async ValueTask<Result<AppConfigView>> Handle(GetAppConfigQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var config = await store.GetAppConfigAsync(cancellationToken) ?? defaults.Defaults;
        return query.UserId is { } userId && userId != Guid.Empty && activeOrders is not null
            ? config with { User = new AppConfigUserView(await activeOrders.CountAsync(userId, cancellationToken)) }
            : config;
    }
}

public sealed record GetContentPageQuery(string Key) : IQuery<Result<PageView>>;

public sealed class GetContentPageQueryValidator : AbstractValidator<GetContentPageQuery>
{
    public GetContentPageQueryValidator()
        => RuleFor(x => x.Key).Must(k => ContentKeys.TryParse(k, out _)).WithMessage("Unknown content page.");
}

public sealed class GetContentPageQueryHandler(IContentReadStore store) : IQueryHandler<GetContentPageQuery, Result<PageView>>
{
    /// <summary>An unpublished page is NOT_FOUND.</summary>
    public async ValueTask<Result<PageView>> Handle(GetContentPageQuery query, CancellationToken cancellationToken)
    {
        if (!ContentKeys.TryParse(query.Key, out var key))
        {
            return ContentErrors.UnknownKey;
        }

        var page = await store.GetPublishedPageAsync(key, cancellationToken);
        if (page is null && key == ContentKey.PartnerTerms)
        {
            return new PageView("Restaurant partner terms", string.Empty, string.Empty);
        }

        return page is null ? CommonErrors.NotFound : page;
    }
}

public sealed record GetSupportInfoQuery : IQuery<Result<SupportInfoView>>;

public sealed class GetSupportInfoQueryHandler(IContentReadStore store, Contracts.IPublicSupportSettings settings) : IQueryHandler<GetSupportInfoQuery, Result<SupportInfoView>>
{
    public async ValueTask<Result<SupportInfoView>> Handle(GetSupportInfoQuery query, CancellationToken cancellationToken)
        => (await store.GetSupportInfoAsync(cancellationToken)) with { Settings = await settings.GetAsync(cancellationToken) };
}

public sealed record GetDocTypesQuery(PartnerAudience Audience) : IQuery<Result<IReadOnlyList<DocTypeView>>>;

public sealed class GetDocTypesQueryValidator : AbstractValidator<GetDocTypesQuery>
{
    public GetDocTypesQueryValidator() => RuleFor(x => x.Audience).IsInEnum();
}

public sealed class GetDocTypesQueryHandler(IContentReadStore store) : IQueryHandler<GetDocTypesQuery, Result<IReadOnlyList<DocTypeView>>>
{
    public async ValueTask<Result<IReadOnlyList<DocTypeView>>> Handle(GetDocTypesQuery query, CancellationToken cancellationToken)
        => Result<IReadOnlyList<DocTypeView>>.Success(await store.ListDocTypesAsync(query.Audience, cancellationToken));
}

public sealed record GetRejectReasonsQuery : IQuery<Result<IReadOnlyList<Contracts.RejectReasonInfo>>>;

public sealed class GetRejectReasonsQueryHandler(Contracts.IRejectReasons reasons)
    : IQueryHandler<GetRejectReasonsQuery, Result<IReadOnlyList<Contracts.RejectReasonInfo>>>
{
    public async ValueTask<Result<IReadOnlyList<Contracts.RejectReasonInfo>>> Handle(GetRejectReasonsQuery query, CancellationToken cancellationToken)
        => Result<IReadOnlyList<Contracts.RejectReasonInfo>>.Success(await reasons.ListAsync(cancellationToken));
}
