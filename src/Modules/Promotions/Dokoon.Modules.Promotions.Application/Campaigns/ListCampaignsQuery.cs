// TDD skeleton (E9)
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Promotions.Application.Campaigns;

public sealed record CampaignDto(Guid Id, string Title, string Text, string ImageUrl, IReadOnlyList<Guid> RestaurantIds);

public sealed record ListCampaignsQuery(Guid? CityId) : IQuery<Result<IReadOnlyList<CampaignDto>>>;

public sealed class ListCampaignsQueryValidator : AbstractValidator<ListCampaignsQuery>;

public sealed class ListCampaignsQueryHandler : IQueryHandler<ListCampaignsQuery, Result<IReadOnlyList<CampaignDto>>>
{
    public ValueTask<Result<IReadOnlyList<CampaignDto>>> Handle(ListCampaignsQuery request, CancellationToken cancellationToken)
        => throw new NotImplementedException();
}
