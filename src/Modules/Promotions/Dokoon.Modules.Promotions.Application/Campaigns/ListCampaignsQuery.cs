using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Promotions.Application.Campaigns;

public sealed record CampaignDto(Guid Id, string Title, string Text, string ImageUrl, IReadOnlyList<Guid> RestaurantIds);

public sealed record ListCampaignsQuery(Guid? CityId) : IQuery<Result<IReadOnlyList<CampaignDto>>>;

public sealed class ListCampaignsQueryValidator : AbstractValidator<ListCampaignsQuery>
{
    public ListCampaignsQueryValidator() => RuleFor(query => query.CityId).Must(id => id != Guid.Empty);
}

public sealed class ListCampaignsQueryHandler(IPromotionReads reads) : IQueryHandler<ListCampaignsQuery, Result<IReadOnlyList<CampaignDto>>>
{
    public async ValueTask<Result<IReadOnlyList<CampaignDto>>> Handle(ListCampaignsQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Result<IReadOnlyList<CampaignDto>>.Success(await reads.CampaignsAsync(request.CityId, cancellationToken));
    }
}
