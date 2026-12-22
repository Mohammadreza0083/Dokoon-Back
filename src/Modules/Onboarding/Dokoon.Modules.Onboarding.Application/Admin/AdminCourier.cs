using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public static class AdminCourierPermissions
{
    public const string Review = "partners.review";
    public const string ManageFleets = "fleets.manage";
}

public sealed record AdminCourierRow(Guid Id, string Name, string Phone, decimal? Rating, int DeliveriesToday,
    string Status, bool Online, Guid? CityId);
public sealed record AdminCourierPage(int Page, int PageSize, int Total, IReadOnlyList<AdminCourierRow> Items);
public sealed record AdminCourierDocument(string Key, string Label, DateOnly? ExpiresAt);
public sealed record AdminCourierProfile(Guid Id, string Name, string Phone, decimal? Rating, int DeliveriesToday,
    string Status, bool Online, Guid? CityId, string CityName, string? ShebaMasked, long Earned, long? CashInHand,
    IReadOnlyList<AdminCourierDocument> Documents);
public sealed record CourierAdminRecord(Domain.Courier Courier, Guid? CityId, bool WorkAllowed);

public interface IAdminCourierStore
{
    Task<(IReadOnlyList<CourierAdminRecord> Items, int Count)> ListAsync(Guid? cityId, string? search,
        string? status, IReadOnlyCollection<Guid> onlineUsers, int skip, int take, CancellationToken ct);
    Task<CourierAdminRecord?> GetAsync(Guid id, Guid? scopedCityId, bool tracked, CancellationToken ct);
    Task<IReadOnlyList<PartnerDocument>> DocumentsAsync(Guid userId, CancellationToken ct);
}

public sealed record ListAdminCouriers(Guid ActorUserId, Guid? CityId, string? Search, string? Status, int Page, int PageSize)
    : IQuery<Result<AdminCourierPage>>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.Review;
}

public sealed class ListAdminCouriersValidator : AbstractValidator<ListAdminCouriers>
{
    public ListAdminCouriersValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.CityId).NotEqual(Guid.Empty);
        RuleFor(x => x.Search).MaximumLength(100);
        RuleFor(x => x.Status).Must(status => status is null or "online" or "active" or "suspended");
        RuleFor(x => x.Page).InclusiveBetween(1, 10_000);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed record GetAdminCourier(Guid ActorUserId, Guid Id) : IQuery<Result<AdminCourierProfile>>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.Review;
}

public sealed class GetAdminCourierValidator : AbstractValidator<GetAdminCourier>
{
    public GetAdminCourierValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
    }
}

public sealed record CourierSuspensionInput(bool? Suspended, string? Reason, string? Password)
{
    public override string ToString() => nameof(CourierSuspensionInput);
}

public sealed record SuspendAdminCourier(Guid ActorUserId, Guid Id, CourierSuspensionInput Input)
    : ICommand<Result<AdminCourierProfile>>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.Review;
}

public sealed class SuspendAdminCourierValidator : AbstractValidator<SuspendAdminCourier>
{
    public SuspendAdminCourierValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.Input.Suspended).NotNull();
        RuleFor(x => (x.Input.Reason ?? string.Empty).Trim()).NotEmpty().Length(10, 500);
        RuleFor(x => x.Input.Password).NotEmpty().MaximumLength(256);
    }
}

public sealed class AdminCourierHandler(IAdminCityScope scopes, IAdminCourierStore store, ICourierActivityReader activity,
    IUserDirectory users, IPublicCityNames cities, IAdminRiskConfirmation confirmation, IAdminAuditLog audit,
    TimeProvider clock, AdminCourierDocuments documents, IEnumerable<ICourierCashReader> cashReaders)
    : IQueryHandler<ListAdminCouriers, Result<AdminCourierPage>>,
      IQueryHandler<GetAdminCourier, Result<AdminCourierProfile>>,
      ICommandHandler<SuspendAdminCourier, Result<AdminCourierProfile>>
{
    public async ValueTask<Result<AdminCourierPage>> Handle(ListAdminCouriers request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null || (request.CityId is { } cityId && !scope.Allows(cityId)))
        {
            return CommonErrors.Forbidden;
        }

        var online = request.Status == "online" ? await activity.OnlineCourierIdsAsync(cancellationToken) : [];
        var (items, count) = await store.ListAsync(scope.CityId ?? request.CityId, request.Search?.Trim(),
            request.Status, online, (request.Page - 1) * request.PageSize, request.PageSize, cancellationToken);
        var rows = new List<AdminCourierRow>(items.Count);
        foreach (var item in items)
        {
            rows.Add((await ReadActivityAsync(item, cancellationToken)).Row);
        }

        return new AdminCourierPage(request.Page, request.PageSize, count, rows);
    }

    public async ValueTask<Result<AdminCourierProfile>> Handle(GetAdminCourier request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var row = await store.GetAsync(request.Id, scope.CityId, tracked: false, cancellationToken);
        return row is null ? CommonErrors.NotFound : await ProfileAsync(row, cancellationToken);
    }

    public async ValueTask<Result<AdminCourierProfile>> Handle(SuspendAdminCourier request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        var row = await store.GetAsync(request.Id, scope.CityId, tracked: true, cancellationToken);
        if (row is null)
        {
            return CommonErrors.NotFound;
        }

        var confirmed = await confirmation.VerifyAsync(request.ActorUserId, request.Input.Password!, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        if (request.Input.Suspended == true)
        {
            var suspended = row.Courier.Suspend(clock.GetUtcNow());
            if (suspended.IsFailure)
            {
                return suspended.Error;
            }
        }
        else
        {
            row.Courier.Reinstate();
        }

        await audit.WriteAsync(request.ActorUserId,
            request.Input.Suspended == true ? "courier.suspended" : "courier.reinstated",
            request.Id.ToString(), cancellationToken);
        return await ProfileAsync(row, cancellationToken);
    }

    private async Task<(AdminCourierRow Row, CourierActivity Activity)> ReadActivityAsync(CourierAdminRecord row, CancellationToken ct)
    {
        var courier = row.Courier;
        var dispatch = await activity.GetAsync(courier.UserId, clock.GetUtcNow(), ct);
        var phone = await users.PhoneOfAsync(courier.UserId, ct);
        var maskedPhone = phone is { Length: >= 7 } ? $"{phone[..3]}****{phone[^4..]}" : string.Empty;
        var suspended = courier.Status == CourierStatus.Suspended;
        return (new AdminCourierRow(courier.Id, courier.Name, maskedPhone, null, dispatch.DeliveriesToday,
            suspended ? "SUSPENDED" : "ACTIVE", dispatch.Online && !suspended && row.WorkAllowed, row.CityId), dispatch);
    }

    private async Task<AdminCourierProfile> ProfileAsync(CourierAdminRecord item, CancellationToken ct)
    {
        var (row, dispatch) = await ReadActivityAsync(item, ct);
        var cityName = item.CityId is { } city ? await cities.GetNameAsync(city, ct) : null;
        var sheba = Sheba.Create(item.Courier.Sheba);
        var cashReader = cashReaders.SingleOrDefault();
        long? cash = cashReader is null ? null : await cashReader.CashHeldAsync(item.Courier.UserId, clock.GetUtcNow(), ct);
        return new AdminCourierProfile(row.Id, row.Name, row.Phone, row.Rating, row.DeliveriesToday, row.Status,
            row.Online, row.CityId, cityName ?? string.Empty, sheba.IsSuccess ? sheba.Value.Masked : null,
            dispatch.Earned, cash, await documents.GetAsync(item.Courier.UserId, ct));
    }
}
