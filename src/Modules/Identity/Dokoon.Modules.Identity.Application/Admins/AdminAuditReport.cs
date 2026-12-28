using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Exports;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Identity.Application.Admins;

public sealed record AdminAuditActor(string Id, string Name);
public sealed record AdminAuditAction(string Code, string Label);
public sealed record AdminExportAuditDetails(Guid? CityId, int ReportedRows, string Ip);
public sealed record AdminAuditItem(Guid Id, DateTimeOffset At, AdminAuditActor Actor, string Action, string Target,
    string Ip, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ActionLabel, object? Before, object? After);
public sealed record AdminAuditPage(int Page, int PageSize, int Total, IReadOnlyList<AdminAuditItem> Items);
public sealed record AdminAuditFacets(IReadOnlyList<AdminAuditActor> Actors, IReadOnlyList<AdminAuditAction> Actions);
public sealed record AdminAuditExportColumn(string Key, string Label, string Kind);
public sealed record AdminAuditExport(string Title, IReadOnlyList<AdminAuditExportColumn> Columns,
    IReadOnlyList<object?[]> Rows, bool Truncated);

public interface IAdminAuditReportStore
{
    Task<Guid?> ResolveAdminIdAsync(Guid userId, CancellationToken ct);
    Task<AdminAuditPage> ListAsync(ListAdminAuditQuery query, DateTimeOffset? fromUtc, DateTimeOffset? untilUtc, CancellationToken ct);
    Task<AdminAuditFacets> FacetsAsync(CancellationToken ct);
}

public sealed record ListAdminAuditQuery(Guid ActorUserId, string? Actor, string? Action, DateOnly? From, DateOnly? To,
    int Page, int PageSize) : IQuery<Result<AdminAuditPage>>, IAdminRequest
{
    public string Permission => AdminPermissions.AuditView;
}

public sealed record GetAdminAuditFacetsQuery(Guid ActorUserId) : IQuery<Result<AdminAuditFacets>>, IAdminRequest
{
    public string Permission => AdminPermissions.AuditView;
}

public sealed record ExportAdminAuditCommand(ListAdminAuditQuery Filters, string? RemoteIp)
    : ICommand<Result<AdminAuditExport>>, IAdminRequest
{
    public Guid ActorUserId => Filters.ActorUserId;
    public string Permission => AdminPermissions.AuditView;
}

public sealed record RecordAdminExportCommand(Guid ActorUserId, string? List, Guid? CityId, int? Rows,
    IReadOnlyDictionary<string, string?>? Filters, string? RemoteIp) : ICommand<Result>, IAdminRequest
{
    // Validate the list key first. The handler then checks its specific permission before recording.
    public string? Permission => null;
}

public sealed record GetAdminExportScopeQuery(Guid ActorUserId, string? List, Guid? CityId) : IQuery<Result<string>>, IAdminRequest
{
    public string? Permission => null;
}

/// <summary>Any export key without its own endpoint. Lists that exist are served by the module that owns them.</summary>
public sealed record GetUnsupportedExportQuery(Guid ActorUserId, string? List) : IQuery<Result>, IAdminRequest
{
    public string? Permission => null;
}

public static class AdminExportAuditLists
{
    public const string ExportAction = "export";
    public const string ExportServedAction = "export.served";
    public const int MaximumReportedRows = 10_000;

    public static (string Permission, bool Global)? Access(string? list) => list switch
    {
        "audit" => (AdminPermissions.AuditView, true),
        "orders" => (AdminPermissions.OrdersView, false),
        "customers" => (AdminPermissions.UsersView, false),
        "commission" or "settlements-restaurant" or "settlements-courier" => (AdminPermissions.PaymentsManage, false),
        _ => null,
    };
}

public sealed class ListAdminAuditQueryValidator : AbstractValidator<ListAdminAuditQuery>
{
    public ListAdminAuditQueryValidator()
    {
        RuleFor(query => query.ActorUserId).NotEmpty();
        RuleFor(query => query.Actor).MaximumLength(64);
        RuleFor(query => query.Action).Matches("^[A-Z_]{1,40}$");
        RuleFor(query => query.To).Must((query, until) => query.From is null || until is null || until >= query.From)
            .WithMessage("The last day must not precede the first day.");
        RuleFor(query => query.Page).InclusiveBetween(1, 10_000);
        RuleFor(query => query.PageSize).InclusiveBetween(1, 100);
    }
}

public sealed class GetAdminAuditFacetsQueryValidator : AbstractValidator<GetAdminAuditFacetsQuery>
{
    public GetAdminAuditFacetsQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class ExportAdminAuditCommandValidator : AbstractValidator<ExportAdminAuditCommand>
{
    public ExportAdminAuditCommandValidator()
        => RuleFor(command => command.Filters).NotNull().SetValidator(new ListAdminAuditQueryValidator());
}

public sealed class RecordAdminExportCommandValidator : AbstractValidator<RecordAdminExportCommand>
{
    public RecordAdminExportCommandValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.List).Must(list => AdminExportAuditLists.Access(list) is not null)
            .WithMessage("The list does not support export.");
        RuleFor(command => command.Rows).NotNull().InclusiveBetween(0, AdminExportAuditLists.MaximumReportedRows);
        RuleFor(command => command.Filters).Must(filters => filters is { Count: <= 32 }
            && filters.All(pair => pair.Key.Length is > 0 and <= 64 && pair.Value is { Length: <= 100 }))
            .WithMessage("Provide at most 32 named filters with values of at most 100 characters.");
    }
}

public sealed class GetAdminExportScopeQueryValidator : AbstractValidator<GetAdminExportScopeQuery>
{
    public GetAdminExportScopeQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class GetUnsupportedExportQueryValidator : AbstractValidator<GetUnsupportedExportQuery>
{
    // The key is deliberately not validated: a malformed key gets the same 404 as an unknown one.
    public GetUnsupportedExportQueryValidator() => RuleFor(query => query.ActorUserId).NotEmpty();
}

public sealed class GetUnsupportedExportHandler : IQueryHandler<GetUnsupportedExportQuery, Result>
{
    public ValueTask<Result> Handle(GetUnsupportedExportQuery query, CancellationToken cancellationToken)
        => ValueTask.FromResult<Result>(CommonErrors.NotFound);
}

public sealed class AdminAuditReportHandler(IAdminAuditReportStore store, IAdminCityScope scopes, IPermissionChecker permissions,
    IAuditLog audit, TimeProvider clock)
    : IQueryHandler<ListAdminAuditQuery, Result<AdminAuditPage>>,
      IQueryHandler<GetAdminAuditFacetsQuery, Result<AdminAuditFacets>>,
      IQueryHandler<GetAdminExportScopeQuery, Result<string>>,
      ICommandHandler<ExportAdminAuditCommand, Result<AdminAuditExport>>,
      ICommandHandler<RecordAdminExportCommand, Result>
{
    private const int AuditExportLimit = 500;
    private static readonly AdminAuditExportColumn[] ExportColumns =
    [
        new("at", "\u0632\u0645\u0627\u0646", "datetime"),
        new("actor", "\u0627\u062F\u0645\u06CC\u0646", "text"),
        new("action", "\u0627\u0642\u062F\u0627\u0645", "text"),
        new("target", "\u0645\u0648\u0631\u062F", "text"),
        new("ip", "IP", "text"),
    ];
    private static readonly Error ForbiddenRole = new("FORBIDDEN_ROLE", "This operation is limited to global administrators.", ErrorKind.Forbidden);
    private static readonly TimeZoneInfo Tehran = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public async ValueTask<Result<AdminAuditPage>> Handle(ListAdminAuditQuery query, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(query.ActorUserId, cancellationToken) is not { CityId: null })
        {
            return ForbiddenRole;
        }

        var (from, until) = Range(query);
        return await store.ListAsync(query, from, until, cancellationToken);
    }

    public async ValueTask<Result<AdminAuditFacets>> Handle(GetAdminAuditFacetsQuery query, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(query.ActorUserId, cancellationToken) is not { CityId: null })
        {
            return ForbiddenRole;
        }

        return await store.FacetsAsync(cancellationToken);
    }

    public async ValueTask<Result<AdminAuditExport>> Handle(ExportAdminAuditCommand command, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(command.ActorUserId, cancellationToken) is not { CityId: null }
            || await store.ResolveAdminIdAsync(command.ActorUserId, cancellationToken) is not { } adminId)
        {
            return ForbiddenRole;
        }

        var (from, until) = Range(command.Filters);
        var page = await store.ListAsync(command.Filters with { Page = 1, PageSize = AuditExportLimit }, from, until, cancellationToken);
        var rows = page.Items.Select(item => SpreadsheetCells.Row(item.At, item.Actor.Name, item.ActionLabel ?? item.Action,
            item.Target, item.Ip)).ToArray();
        Record(adminId, AdminExportAuditLists.ExportServedAction, "audit", null, rows.Length, command.RemoteIp);
        return new AdminAuditExport("\u06AF\u0632\u0627\u0631\u0634 \u0641\u0639\u0627\u0644\u06CC\u062A", ExportColumns, rows, page.Total > rows.Length);
    }

    public async ValueTask<Result> Handle(RecordAdminExportCommand command, CancellationToken cancellationToken)
    {
        var scope = await CanRecordAsync(command.ActorUserId, command.List, command.CityId, cancellationToken);
        if (scope.IsFailure)
        {
            return scope.Error;
        }

        if (await store.ResolveAdminIdAsync(command.ActorUserId, cancellationToken) is not { } adminId)
        {
            return CommonErrors.Forbidden;
        }

        Record(adminId, AdminExportAuditLists.ExportAction, command.List!, scope.Value, command.Rows!.Value, command.RemoteIp);
        return Result.Success();
    }

    public async ValueTask<Result<string>> Handle(GetAdminExportScopeQuery query, CancellationToken cancellationToken)
    {
        var access = await CanRecordAsync(query.ActorUserId, query.List, query.CityId, cancellationToken);
        return access.IsFailure ? access.Error : access.Value?.ToString() ?? "all";
    }

    private async Task<Result<Guid?>> CanRecordAsync(Guid actor, string? list, Guid? requestedCity, CancellationToken ct)
    {
        if (AdminExportAuditLists.Access(list) is not { } rule)
        {
            return CommonErrors.BadRequest;
        }

        var scope = await scopes.GetAsync(actor, ct);
        if (scope is null || !await permissions.HasAsync(actor, rule.Permission, ct))
        {
            return CommonErrors.Forbidden;
        }

        if (rule.Global && scope.CityId is not null)
        {
            return ForbiddenRole;
        }

        return Result<Guid?>.Success(rule.Global ? null : scope.CityId ?? requestedCity);
    }

    private void Record(Guid adminId, string action, string list, Guid? city, int rows, string? ip)
    {
        var details = new AdminExportAuditDetails(city, rows, AdminAuditPrivacy.MaskIp(ip));
        audit.Record(AuditEntry.Record(adminId, action, "list", list, JsonSerializer.Serialize(details), clock.GetUtcNow()));
    }

    private static (DateTimeOffset? From, DateTimeOffset? Until) Range(ListAdminAuditQuery query)
        => (query.From is { } first ? StartOfDay(first) : null,
            query.To is { } last && last < DateOnly.MaxValue ? StartOfDay(last.AddDays(1)) : null);

    private static DateTimeOffset StartOfDay(DateOnly date)
    {
        var midnight = date.ToDateTime(TimeOnly.MinValue);
        while (Tehran.IsInvalidTime(midnight))
        {
            midnight = midnight.AddMinutes(1);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(midnight, Tehran));
    }
}

public static class AdminAuditPrivacy
{
    public static string MaskIp(string? raw)
    {
        if (!IPAddress.TryParse(raw, out var address))
        {
            return string.Empty;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var bytes = address.GetAddressBytes();
        var retainedBytes = address.AddressFamily == AddressFamily.InterNetwork ? 3 : 6;
        Array.Clear(bytes, retainedBytes, bytes.Length - retainedBytes);
        return $"{new IPAddress(bytes)}/{retainedBytes * 8}";
    }
}
