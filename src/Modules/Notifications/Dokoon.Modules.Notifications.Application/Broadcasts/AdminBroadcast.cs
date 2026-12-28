using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Notifications.Application.Broadcasts;

public static class BroadcastPermissions
{
    public const string Send = "notifications.broadcast";
}

public sealed record BroadcastInput(string? Audience, Guid? CityId, string? Channel, string? Title, string? Message, string? Reason)
{
    public override string ToString() => nameof(BroadcastInput);
}

public sealed record BroadcastJob(Guid Id, string Status, int Sent, int Failed);

public interface IAdminBroadcastJobs
{
    Task<Result<BroadcastJob>> QueueAsync(Guid actorUserId, BroadcastInput input, CancellationToken ct);
    Task<BroadcastJob?> FindAsync(Guid id, Guid? cityId, CancellationToken ct);
}

public sealed record QueueBroadcast(Guid ActorUserId, BroadcastInput Input) : ICommand<Result<BroadcastJob>>, IAdminRequest
{
    public string Permission => BroadcastPermissions.Send;
}

public sealed record GetBroadcast(Guid ActorUserId, Guid Id) : IQuery<Result<BroadcastJob>>, IAdminRequest
{
    public string Permission => BroadcastPermissions.Send;
}

public sealed class QueueBroadcastValidator : AbstractValidator<QueueBroadcast>
{
    public QueueBroadcastValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Input.CityId).NotEqual(Guid.Empty);
        RuleFor(request => request.Input.Audience).Must(value => value is "customers" or "restaurants" or "couriers");
        RuleFor(request => request.Input.Channel).Must(value => value is "push" or "sms");
        RuleFor(request => request.Input.Title).NotEmpty().MaximumLength(100).When(request => request.Input.Title is not null);
        RuleFor(request => request.Input.Message).NotEmpty().MaximumLength(500);
        RuleFor(request => request.Input.Reason).NotEmpty().MaximumLength(500);
    }
}

public sealed class GetBroadcastValidator : AbstractValidator<GetBroadcast>
{
    public GetBroadcastValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
    }
}

public sealed class AdminBroadcastHandler(IAdminCityScope scopes, IAdminBroadcastJobs queue)
    : ICommandHandler<QueueBroadcast, Result<BroadcastJob>>, IQueryHandler<GetBroadcast, Result<BroadcastJob>>
{
    public async ValueTask<Result<BroadcastJob>> Handle(QueueBroadcast request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        var cityId = request.Input.CityId ?? scope?.CityId;
        if (scope is null || !scope.Allows(cityId))
        {
            return CommonErrors.Forbidden;
        }

        return await queue.QueueAsync(request.ActorUserId, request.Input with { CityId = cityId }, cancellationToken);
    }

    public async ValueTask<Result<BroadcastJob>> Handle(GetBroadcast request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var broadcast = await queue.FindAsync(request.Id, scope.CityId, cancellationToken);
        return broadcast is null ? CommonErrors.NotFound : broadcast;
    }
}
