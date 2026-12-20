using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Promotions.Application.Campaigns;

public sealed record GetCampaignQuery(Guid Id) : IQuery<Result<CampaignDto>>;

// The route binds the identifier as a UUID. Any parsed value can be looked up and return 404.
public sealed class GetCampaignQueryValidator : AbstractValidator<GetCampaignQuery>;

public sealed class GetCampaignQueryHandler(IPromotionReads reads) : IQueryHandler<GetCampaignQuery, Result<CampaignDto>>
{
    public async ValueTask<Result<CampaignDto>> Handle(GetCampaignQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var campaign = await reads.CampaignAsync(request.Id, cancellationToken);
        return campaign is null ? CommonErrors.NotFound : campaign;
    }
}
