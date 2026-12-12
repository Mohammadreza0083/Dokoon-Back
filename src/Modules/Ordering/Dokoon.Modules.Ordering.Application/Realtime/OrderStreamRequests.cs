using System.Text.Json;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.Realtime;

/// <summary>Section "Ordering": the accept window and the stream ticket lifetime.</summary>
public sealed class OrderStreamOptions
{
    public const int DefaultTicketTtlSeconds = 30;
    public const int MinTicketTtlSeconds = 1;
    public const int MaxTicketTtlSeconds = 120;

    public int StreamTicketTtlSeconds { get; set; } = DefaultTicketTtlSeconds;
}

/// <summary>What a claimed ticket grants: the manager's restaurant stream.</summary>
public sealed record StreamTicketClaim(Guid UserId, Guid RestaurantId);

/// <summary>Short-lived, single-use tickets. The implementation stores only a hash.</summary>
public interface IStreamTicketStore
{
    Task<string> IssueAsync(Guid userId, Guid restaurantId, TimeSpan ttl, CancellationToken ct);

    /// <returns>The claim, or null when the ticket is unknown, already used or expired.</returns>
    Task<StreamTicketClaim?> ClaimAsync(string ticket, CancellationToken ct);
}

/// <summary>One realtime frame as the transport sends it.</summary>
public sealed record RealtimeFrame(string Event, JsonElement Data);

/// <summary>An open subscription: already registered when the method returns, disposed when done.</summary>
public interface IOrderStreamSubscription : IAsyncDisposable
{
    IAsyncEnumerable<RealtimeFrame> Frames { get; }
}

/// <summary>The realtime bus behind an Application port, so the endpoints never touch Redis.</summary>
public interface IOrderStreamSource
{
    Task<IOrderStreamSubscription> SubscribeOrderAsync(Guid orderId, CancellationToken ct);

    Task<IOrderStreamSubscription> SubscribeRestaurantAsync(Guid restaurantId, CancellationToken ct);
}

/// <summary>The first SSE frame: enough to render the StepBar without a second request.</summary>
public sealed record OrderStreamSnapshot(string Status, int Step, int EtaMin, int EtaMax, bool Terminal);

public interface IOrderStreamReader
{
    Task<OrderStreamSnapshot?> SnapshotAsync(Guid orderId, Guid userId, CancellationToken ct);
}

// ---- Tickets ----
public sealed record StreamTicketInfo(string Ticket, int ExpiresInSec);

public sealed record IssueStreamTicketCommand(Guid ManagerId) : ICommand<Result<StreamTicketInfo>>;

public sealed class IssueStreamTicketCommandValidator : AbstractValidator<IssueStreamTicketCommand>
{
    public IssueStreamTicketCommandValidator() => RuleFor(command => command.ManagerId).NotEmpty();
}

public sealed class IssueStreamTicketHandler(IRestaurantCatalog catalog, IStreamTicketStore tickets, OrderStreamOptions options)
    : ICommandHandler<IssueStreamTicketCommand, Result<StreamTicketInfo>>
{
    public async ValueTask<Result<StreamTicketInfo>> Handle(IssueStreamTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var restaurantId = await catalog.RestaurantOfManagerAsync(command.ManagerId, cancellationToken);
        if (restaurantId is null || !await catalog.IsVisibleAsync(restaurantId.Value, cancellationToken))
        {
            return CommonErrors.Forbidden;
        }

        var ttl = TimeSpan.FromSeconds(options.StreamTicketTtlSeconds);
        var ticket = await tickets.IssueAsync(command.ManagerId, restaurantId.Value, ttl, cancellationToken);
        return new StreamTicketInfo(ticket, (int)ttl.TotalSeconds);
    }
}

public sealed record ClaimStreamTicketCommand(string Ticket) : ICommand<Result<StreamTicketClaim>>;

public sealed class ClaimStreamTicketCommandValidator : AbstractValidator<ClaimStreamTicketCommand>
{
    public ClaimStreamTicketCommandValidator()
        => RuleFor(command => command.Ticket).NotEmpty().MaximumLength(128);
}

public sealed class ClaimStreamTicketHandler(IStreamTicketStore tickets)
    : ICommandHandler<ClaimStreamTicketCommand, Result<StreamTicketClaim>>
{
    public async ValueTask<Result<StreamTicketClaim>> Handle(ClaimStreamTicketCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var claim = await tickets.ClaimAsync(command.Ticket, cancellationToken);
        return claim is null ? CommonErrors.Unauthorized : claim;
    }
}

// ---- Stream reads ----
public sealed record GetOrderStreamSnapshotQuery(Guid UserId, Guid OrderId) : IQuery<Result<OrderStreamSnapshot>>;

public sealed class GetOrderStreamSnapshotQueryValidator : AbstractValidator<GetOrderStreamSnapshotQuery>
{
    public GetOrderStreamSnapshotQueryValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query.OrderId).NotEmpty();
    }
}

public sealed class GetOrderStreamSnapshotHandler(IOrderStreamReader reader)
    : IQueryHandler<GetOrderStreamSnapshotQuery, Result<OrderStreamSnapshot>>
{
    public async ValueTask<Result<OrderStreamSnapshot>> Handle(GetOrderStreamSnapshotQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var snapshot = await reader.SnapshotAsync(query.OrderId, query.UserId, cancellationToken);
        return snapshot is null ? CommonErrors.NotFound : snapshot;
    }
}

/// <summary>The five-minute recheck: the manager must still run a visible restaurant.</summary>
public sealed record GetRestaurantStreamAccessQuery(Guid UserId, Guid RestaurantId) : IQuery<Result<bool>>;

public sealed class GetRestaurantStreamAccessQueryValidator : AbstractValidator<GetRestaurantStreamAccessQuery>
{
    public GetRestaurantStreamAccessQueryValidator()
    {
        RuleFor(query => query.UserId).NotEmpty();
        RuleFor(query => query.RestaurantId).NotEmpty();
    }
}

public sealed class GetRestaurantStreamAccessHandler(IRestaurantCatalog catalog)
    : IQueryHandler<GetRestaurantStreamAccessQuery, Result<bool>>
{
    public async ValueTask<Result<bool>> Handle(GetRestaurantStreamAccessQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await catalog.RestaurantOfManagerAsync(query.UserId, cancellationToken) == query.RestaurantId
               && await catalog.IsVisibleAsync(query.RestaurantId, cancellationToken);
    }
}
