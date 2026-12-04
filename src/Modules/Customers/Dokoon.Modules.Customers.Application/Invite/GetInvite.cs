// TDD skeleton (E3): parameters are used by the implementation; remove this pragma with it.
#pragma warning disable CS9113
using Dokoon.Modules.Customers.Application.Abstractions;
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
    public ValueTask<Result<InviteDto>> Handle(GetInviteQuery query, CancellationToken cancellationToken) => throw new NotImplementedException();
}

public sealed class GetInviteQueryValidator : AbstractValidator<GetInviteQuery>
{
    public GetInviteQueryValidator() => RuleFor(x => x.UserId).NotEmpty();
}
