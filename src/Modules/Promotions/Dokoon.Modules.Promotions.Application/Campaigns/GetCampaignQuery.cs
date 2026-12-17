// TDD skeleton (E9)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Promotions.Application.Campaigns;

public sealed record GetCampaignQuery(Guid Id) : IQuery<Result<CampaignDto>>;

public sealed class GetCampaignQueryValidator : AbstractValidator<GetCampaignQuery>;

public sealed class GetCampaignQueryHandler : IQueryHandler<GetCampaignQuery, Result<CampaignDto>>
{
    public ValueTask<Result<CampaignDto>> Handle(GetCampaignQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
