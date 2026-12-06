using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Customers.Application.Invite;

public sealed record InviteDto(string Code, string Link, string Text);

/// <summary>GET /me/invite: the customer's own code, with the link and share text from settings.</summary>
public sealed record GetInviteQuery(Guid UserId) : IQuery<Result<InviteDto>>;

public sealed class GetInviteQueryHandler(ICustomerProfileRepository profiles, IInviteTemplate template)
    : IQueryHandler<GetInviteQuery, Result<InviteDto>>
{
    public async ValueTask<Result<InviteDto>> Handle(GetInviteQuery query, CancellationToken cancellationToken)
    {
        var profile = await profiles.GetOrCreateAsync(query.UserId, cancellationToken);
        var code = profile.ReferralCode;
        return profile.IsDeleted ? CustomerErrors.AccountDeleted : new InviteDto(code, template.LinkFor(code), template.TextFor(code));
    }
}

public sealed class GetInviteQueryValidator : AbstractValidator<GetInviteQuery>
{
    public GetInviteQueryValidator() => RuleFor(x => x.UserId).NotEmpty();
}
