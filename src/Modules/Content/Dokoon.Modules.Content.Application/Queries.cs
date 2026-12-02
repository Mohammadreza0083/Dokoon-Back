using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Content.Application;

public sealed record GetAppConfigQuery : IQuery<Result<AppConfigView>>;

#pragma warning disable CS9113 // red phase: removed with the implementation
public sealed class GetAppConfigQueryHandler(IContentReadStore store, IAppConfigDefaults defaults) : IQueryHandler<GetAppConfigQuery, Result<AppConfigView>>
{
    /// <summary>The saved configuration, or the defaults when none is saved.</summary>
    public ValueTask<Result<AppConfigView>> Handle(GetAppConfigQuery query, CancellationToken cancellationToken) => throw new NotImplementedException();
}

public sealed record GetContentPageQuery(string Key) : IQuery<Result<PageView>>;

public sealed class GetContentPageQueryValidator : AbstractValidator<GetContentPageQuery>
{
}

public sealed class GetContentPageQueryHandler(IContentReadStore store) : IQueryHandler<GetContentPageQuery, Result<PageView>>
{
    /// <summary>An unpublished page is NOT_FOUND.</summary>
    public ValueTask<Result<PageView>> Handle(GetContentPageQuery query, CancellationToken cancellationToken) => throw new NotImplementedException();
}

public sealed record GetSupportInfoQuery : IQuery<Result<SupportInfoView>>;

public sealed class GetSupportInfoQueryHandler(IContentReadStore store) : IQueryHandler<GetSupportInfoQuery, Result<SupportInfoView>>
{
    public ValueTask<Result<SupportInfoView>> Handle(GetSupportInfoQuery query, CancellationToken cancellationToken) => throw new NotImplementedException();
}

public sealed record GetDocTypesQuery(PartnerAudience Audience) : IQuery<Result<IReadOnlyList<DocTypeView>>>;

public sealed class GetDocTypesQueryValidator : AbstractValidator<GetDocTypesQuery>
{
}

public sealed class GetDocTypesQueryHandler(IContentReadStore store) : IQueryHandler<GetDocTypesQuery, Result<IReadOnlyList<DocTypeView>>>
{
    public ValueTask<Result<IReadOnlyList<DocTypeView>>> Handle(GetDocTypesQuery query, CancellationToken cancellationToken) => throw new NotImplementedException();
}

public sealed record GetRejectReasonsQuery : IQuery<Result<IReadOnlyList<RejectReasonView>>>;

public sealed class GetRejectReasonsQueryHandler(IContentReadStore store) : IQueryHandler<GetRejectReasonsQuery, Result<IReadOnlyList<RejectReasonView>>>
{
    public ValueTask<Result<IReadOnlyList<RejectReasonView>>> Handle(GetRejectReasonsQuery query, CancellationToken cancellationToken) => throw new NotImplementedException();
}
