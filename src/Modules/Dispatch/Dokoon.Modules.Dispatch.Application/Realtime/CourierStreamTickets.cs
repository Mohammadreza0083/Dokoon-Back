using Dokoon.Modules.Dispatch.Application.Abstractions;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Dispatch.Application.Realtime;

/// <summary>A single-use ticket for the courier WebSocket: the upgrade carries no session header.</summary>
public sealed record CourierStreamTicketDto(string Ticket, DateTimeOffset ExpiresAt);

/// <summary>What a claimed courier ticket grants: the stream of that courier.</summary>
public sealed record CourierStreamClaim(Guid CourierUserId);

/// <summary>The application port over the shared ticket store (Infrastructure owns the Redis adapter).</summary>
public interface ICourierStreamTickets
{
    Task<CourierStreamTicketDto> IssueAsync(Guid courierUserId, CancellationToken ct);
    Task<CourierStreamClaim?> ClaimAsync(string ticket, CancellationToken ct);
}

public sealed record IssueCourierStreamTicketCommand : ICommand<Result<CourierStreamTicketDto>>;

public sealed class IssueCourierStreamTicketCommandValidator : AbstractValidator<IssueCourierStreamTicketCommand>;

public sealed class IssueCourierStreamTicketCommandHandler(ICourierStreamTickets tickets, ICurrentUser currentUser)
    : ICommandHandler<IssueCourierStreamTicketCommand, Result<CourierStreamTicketDto>>
{
    public async ValueTask<Result<CourierStreamTicketDto>> Handle(IssueCourierStreamTicketCommand request,
        CancellationToken cancellationToken)
        => await tickets.IssueAsync(currentUser.UserId, cancellationToken);
}

public sealed record ClaimCourierStreamTicketQuery(string Ticket) : IQuery<Result<CourierStreamClaim>>;

public sealed class ClaimCourierStreamTicketQueryValidator : AbstractValidator<ClaimCourierStreamTicketQuery>
{
    public ClaimCourierStreamTicketQueryValidator()
        => RuleFor(query => query.Ticket).NotEmpty().MaximumLength(128);
}

public sealed class ClaimCourierStreamTicketQueryHandler(ICourierStreamTickets tickets)
    : IQueryHandler<ClaimCourierStreamTicketQuery, Result<CourierStreamClaim>>
{
    public async ValueTask<Result<CourierStreamClaim>> Handle(ClaimCourierStreamTicketQuery request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var claim = await tickets.ClaimAsync(request.Ticket, cancellationToken);
        return claim is null ? CommonErrors.Unauthorized : claim;
    }
}
