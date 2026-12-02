using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Content.Application;

public sealed record GetAppConfigQuery : IQuery<Result<AppConfigView>>;

public sealed class GetAppConfigQueryHandler(IContentReadStore store, IAppConfigDefaults defaults) : IQueryHandler<GetAppConfigQuery, Result<AppConfigView>>
{
    /// <summary>The saved configuration, or the defaults when none is saved.</summary>
    public async ValueTask<Result<AppConfigView>> Handle(GetAppConfigQuery query, CancellationToken cancellationToken)
        => await store.GetAppConfigAsync(cancellationToken) ?? defaults.Defaults;
}

public sealed record GetContentPageQuery(string Key) : IQuery<Result<PageView>>;

public sealed class GetContentPageQueryValidator : AbstractValidator<GetContentPageQuery>
{
    public GetContentPageQueryValidator()
        => RuleFor(x => x.Key).Must(k => ContentKeys.TryParse(k, out _)).WithMessage("Unknown page: use about, terms or privacy.");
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
        return page is null ? CommonErrors.NotFound : page;
    }
}

public sealed record GetSupportInfoQuery : IQuery<Result<SupportInfoView>>;

public sealed class GetSupportInfoQueryHandler(IContentReadStore store) : IQueryHandler<GetSupportInfoQuery, Result<SupportInfoView>>
{
    public async ValueTask<Result<SupportInfoView>> Handle(GetSupportInfoQuery query, CancellationToken cancellationToken)
        => await store.GetSupportInfoAsync(cancellationToken);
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

public sealed record GetRejectReasonsQuery : IQuery<Result<IReadOnlyList<RejectReasonView>>>;

public sealed class GetRejectReasonsQueryHandler(IContentReadStore store) : IQueryHandler<GetRejectReasonsQuery, Result<IReadOnlyList<RejectReasonView>>>
{
    public async ValueTask<Result<IReadOnlyList<RejectReasonView>>> Handle(GetRejectReasonsQuery query, CancellationToken cancellationToken)
        => Result<IReadOnlyList<RejectReasonView>>.Success(await store.ListRejectReasonsAsync(cancellationToken));
}
