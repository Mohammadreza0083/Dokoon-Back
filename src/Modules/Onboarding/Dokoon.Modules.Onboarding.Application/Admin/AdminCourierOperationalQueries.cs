using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Onboarding.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Onboarding.Application.Admin;

public sealed record DocumentExpiration(Guid CourierId, string DocumentType, DateTimeOffset ExpiresAt);
public sealed record ExpiringCourierDocumentRow(Guid Id, Guid CourierId, Guid DocTypeId, DateOnly ExpiresAt);
public sealed record ListAdminFleets(Guid ActorUserId, string? Cursor, int Limit)
    : IQuery<Result<CursorPage<AdminFleetDto>>>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.ManageFleets;
}

public sealed record ListCourierDocumentExpirations(Guid ActorUserId, string? Cursor, int Limit, int WithinDays)
    : IQuery<Result<CursorPage<DocumentExpiration>>>, IAdminRequest
{
    public string Permission => AdminCourierPermissions.Review;
}

public sealed class ListAdminFleetsValidator : AbstractValidator<ListAdminFleets>
{
    public ListAdminFleetsValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Limit).InclusiveBetween(1, 100);
        RuleFor(request => request.Cursor).Must(cursor => cursor is null || CursorCodec.TryDecode(cursor, out _));
    }
}

public sealed class ListCourierDocumentExpirationsValidator : AbstractValidator<ListCourierDocumentExpirations>
{
    public ListCourierDocumentExpirationsValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Limit).InclusiveBetween(1, 100);
        RuleFor(request => request.WithinDays).InclusiveBetween(1, 90);
        RuleFor(request => request.Cursor).Must(cursor => cursor is null || CursorCodec.TryDecode(cursor, out _));
    }
}

public sealed class AdminCourierOperationalQueries(IAdminCityScope scopes, IAdminCourierReviewStore store,
    IPartnerDocTypes types, TimeProvider clock)
    : IQueryHandler<ListAdminFleets, Result<CursorPage<AdminFleetDto>>>,
      IQueryHandler<ListCourierDocumentExpirations, Result<CursorPage<DocumentExpiration>>>
{
    public async ValueTask<Result<CursorPage<AdminFleetDto>>> Handle(ListAdminFleets request, CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        CursorPosition? cursor = CursorCodec.TryDecode(request.Cursor, out var position) ? position : null;
        var fleets = await store.FleetPageAsync(scope.CityId, cursor, request.Limit + 1, cancellationToken);
        var last = fleets.Count > request.Limit ? fleets[request.Limit - 1] : null;
        var next = last is null ? null : CursorCodec.Encode(new CursorPosition(last.CreatedAt, last.Id));
        return new CursorPage<AdminFleetDto>(fleets.Take(request.Limit).Select(AdminFleetDto.From).ToArray(), next);
    }

    public async ValueTask<Result<CursorPage<DocumentExpiration>>> Handle(ListCourierDocumentExpirations request,
        CancellationToken cancellationToken)
    {
        var scope = await scopes.GetAsync(request.ActorUserId, cancellationToken);
        if (scope is null)
        {
            return CommonErrors.Forbidden;
        }

        CursorPosition? cursor = CursorCodec.TryDecode(request.Cursor, out var position) ? position : null;
        var today = OnboardingTime.Today(clock.GetUtcNow());
        var rows = await store.DocumentExpirationPageAsync(scope.CityId, today, today.AddDays(request.WithinDays), cursor,
            request.Limit + 1, cancellationToken);
        var definitions = (await types.ActiveAsync(PartnerKind.Courier, cancellationToken)).ToDictionary(type => type.Id);
        var last = rows.Count > request.Limit ? rows[request.Limit - 1] : null;
        var next = last is null ? null : CursorCodec.Encode(new CursorPosition(AtUtcMidnight(last.ExpiresAt), last.Id));
        var items = rows.Take(request.Limit).Select(row => new DocumentExpiration(row.CourierId,
            definitions.TryGetValue(row.DocTypeId, out var definition) ? definition.Key : row.DocTypeId.ToString(),
            new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(row.ExpiresAt.ToDateTime(TimeOnly.MinValue), OnboardingTime.Tehran))))
            .ToArray();
        return new CursorPage<DocumentExpiration>(items, next);
    }

    private static DateTimeOffset AtUtcMidnight(DateOnly date) => new(date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
}
