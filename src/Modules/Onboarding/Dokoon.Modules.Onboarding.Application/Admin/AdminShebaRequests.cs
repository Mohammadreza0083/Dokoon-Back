using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using Dokoon.SharedKernel.Text;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public sealed record AdminShebaRequest(Guid Id, string Kind, string Name, string OwnerName, string HolderName, string Bank,
    string? OldSheba, string NewSheba, bool HolderMatches, bool OtpVerified, DateTimeOffset SubmittedAt, string Status);
public sealed record AdminShebaRequestPage(int Page, int PageSize, int Total, IReadOnlyList<AdminShebaRequest> Items);

public sealed record ListShebaRequestsQuery(Guid ActorUserId, string Status, int Page, int PageSize)
    : IQuery<Result<AdminShebaRequestPage>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
}

/// <summary>Repeated before a stored answer is replayed: an admin who lost global access gets nothing back.</summary>
public sealed record AuthorizeShebaDecisionQuery(Guid ActorUserId) : IQuery<Result<string>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
}

public sealed record DecideShebaRequestCommand(Guid ActorUserId, Guid Id, string Decision, string Reason, string Password)
    : ICommand<Result<AdminShebaRequest>>, IAdminRequest
{
    public string Permission => RegistrationAdminPolicy.Review;
    public override string ToString() => nameof(DecideShebaRequestCommand);
}

public sealed class ListShebaRequestsQueryValidator : AbstractValidator<ListShebaRequestsQuery>
{
    public ListShebaRequestsQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Status).Must(status => status is "PENDING" or "APPROVED" or "REJECTED");
        RuleFor(query => query.Page).InclusiveBetween(1, int.MaxValue / 100);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class AuthorizeShebaDecisionQueryValidator : AbstractValidator<AuthorizeShebaDecisionQuery>
{
    public AuthorizeShebaDecisionQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class DecideShebaRequestCommandValidator : AbstractValidator<DecideShebaRequestCommand>
{
    public DecideShebaRequestCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Decision).Must(decision => decision is "APPROVE" or "REJECT");
        RuleFor(command => command.Reason).Cascade(CascadeMode.Stop).NotEmpty().MaximumLength(ShebaChangeRequest.ReasonMaxLength)
            .Must(reason => reason.Trim().Length >= 10);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(128);
    }
}

/// <summary>Requests of one status, newest first.</summary>
public sealed class ShebaRequestsByStatus : Specification<ShebaChangeRequest>
{
    public ShebaRequestsByStatus(ShebaChangeStatus status)
    {
        Where(request => request.Status == status);
        OrderByDescending(request => request.RequestedAt);
        OrderByDescending(request => request.Id);
    }
}

/// <summary>A request with the partner's display name and the account that is active now.</summary>
public sealed record ShebaRequestRow(ShebaChangeRequest Request, string Name, string? CurrentSheba);

public interface IAdminShebaRequests
{
    Task<(int Total, IReadOnlyList<ShebaRequestRow> Rows)> ListAsync(ShebaRequestsByStatus filter, int skip, int take, CancellationToken ct);

    /// <summary>Locks the row until the command's transaction ends, so two decisions cannot both see it pending.</summary>
    Task<ShebaChangeRequest?> FindForUpdateAsync(Guid id, CancellationToken ct);
}

/// <summary>
/// Asks the banking network who owns an account. No provider is chosen yet, so the registered implementation
/// answers null and every request is shown as not matching: the reviewer has to check the holder.
/// </summary>
public interface IShebaHolderLookup
{
    /// <returns>The holder's name, or null when it is unknown.</returns>
    Task<string?> HolderNameAsync(string sheba, CancellationToken ct);
}

public sealed class UnavailableShebaHolderLookup : IShebaHolderLookup
{
    public Task<string?> HolderNameAsync(string sheba, CancellationToken ct) => Task.FromResult<string?>(null);
}

public sealed class AdminShebaRequestHandler(IAdminCityScope scopes, IAdminRiskConfirmation risk, IAdminShebaRequests requests,
    IRestaurantApplications applications, ICouriers couriers, IShebaHolderLookup holders, TimeProvider clock)
    : IQueryHandler<ListShebaRequestsQuery, Result<AdminShebaRequestPage>>,
      IQueryHandler<AuthorizeShebaDecisionQuery, Result<string>>,
      ICommandHandler<DecideShebaRequestCommand, Result<AdminShebaRequest>>
{
    private static readonly Error SuperOnly = new("FORBIDDEN_ROLE", "Only a super admin may review Sheba changes.", ErrorKind.Forbidden);

    public async ValueTask<Result<AdminShebaRequestPage>> Handle(ListShebaRequestsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await IsSuperAsync(query.ActorUserId, cancellationToken))
        {
            return SuperOnly;
        }

        var status = query.Status switch
        {
            "APPROVED" => ShebaChangeStatus.Approved,
            "REJECTED" => ShebaChangeStatus.Rejected,
            _ => ShebaChangeStatus.Pending,
        };
        var (total, rows) = await requests.ListAsync(new ShebaRequestsByStatus(status), (query.Page - 1) * query.PageSize,
            query.PageSize, cancellationToken);
        var items = new List<AdminShebaRequest>(rows.Count);
        foreach (var row in rows)
        {
            items.Add(await MapAsync(row, cancellationToken));
        }

        return new AdminShebaRequestPage(query.Page, query.PageSize, total, items);
    }

    public async ValueTask<Result<string>> Handle(AuthorizeShebaDecisionQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await IsSuperAsync(query.ActorUserId, cancellationToken) ? "global" : SuperOnly;
    }

    public async ValueTask<Result<AdminShebaRequest>> Handle(DecideShebaRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await IsSuperAsync(command.ActorUserId, cancellationToken))
        {
            return SuperOnly;
        }

        var confirmed = await risk.VerifyAsync(command.ActorUserId, command.Password, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        // The contract has no 404 here: an unknown request is, like a decided one, not waiting for review.
        if (await requests.FindForUpdateAsync(command.Id, cancellationToken) is not { Status: ShebaChangeStatus.Pending } request)
        {
            return OnboardingErrors.ShebaRequestNotPending;
        }

        var approve = command.Decision == "APPROVE";
        var now = clock.GetUtcNow();
        Result decided;
        string? name;
        if (request.Kind == DocumentOwner.Restaurant)
        {
            var restaurant = await applications.FindAsync(request.UserId, cancellationToken);
            name = restaurant?.Name;
            decided = !approve ? request.Reject(restaurant?.Sheba, command.ActorUserId, command.Reason, now)
                : restaurant is null ? OnboardingErrors.ShebaApplicantNotEligible
                : request.Approve(restaurant, command.ActorUserId, command.Reason, now);
        }
        else
        {
            var courier = await couriers.FindAsync(request.UserId, cancellationToken);
            name = courier?.Name;
            decided = !approve ? request.Reject(courier?.Sheba, command.ActorUserId, command.Reason, now)
                : courier is null ? OnboardingErrors.ShebaApplicantNotEligible
                : request.Approve(courier, command.ActorUserId, command.Reason, now);
        }

        return decided.IsFailure
            ? decided.Error
            : await MapAsync(new ShebaRequestRow(request, name ?? string.Empty, request.PreviousSheba), cancellationToken);
    }

    private async Task<bool> IsSuperAsync(Guid actor, CancellationToken ct)
        => await scopes.GetAsync(actor, ct) is { CityId: null };

    private async Task<AdminShebaRequest> MapAsync(ShebaRequestRow row, CancellationToken ct)
    {
        var request = row.Request;
        var holder = await holders.HolderNameAsync(request.NewSheba, ct) ?? string.Empty;
        var normalizedHolder = PersianText.Normalize(holder);
        var old = request.Status == ShebaChangeStatus.Pending ? row.CurrentSheba : request.PreviousSheba;

        // Registration stores one name per partner, so it is both the display name and the owner name. A request is
        // only stored after the applicant confirmed a fresh SMS code, hence otpVerified is always true.
        return new AdminShebaRequest(request.Id, request.Kind == DocumentOwner.Restaurant ? "RESTAURANT" : "COURIER",
            row.Name, row.Name, holder, IranianBanks.NameOf(request.NewSheba), ShebaChangeRequest.Mask(old),
            ShebaChangeRequest.Mask(request.NewSheba) ?? string.Empty,
            normalizedHolder.Length > 0 && normalizedHolder == PersianText.Normalize(row.Name),
            OtpVerified: true, request.RequestedAt, request.Status.ToString().ToUpperInvariant());
    }
}
