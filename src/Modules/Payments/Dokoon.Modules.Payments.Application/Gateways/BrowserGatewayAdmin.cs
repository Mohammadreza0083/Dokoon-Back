using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Gateways;

public sealed record BrowserGatewayProvider(string Id, string Label);
public sealed record BrowserGatewayList(IReadOnlyList<BrowserGateway> Items, IReadOnlyList<BrowserGatewayProvider> Providers);
public sealed record BrowserGateway(Guid Id, string Name, string Provider, string ProviderLabel, string Status,
    bool IsDefault, decimal? FeePercent, string MerchantMasked, bool Tested, int InFlight, int PendingCount,
    int? SuccessRate24h, DateTimeOffset? LastTxnAt);
public sealed record BrowserGatewayActivity(int Pending, int OutstandingRefunds, int Successes, int CompletedAttempts,
    DateTimeOffset? LastTxnAt)
{
    public static readonly BrowserGatewayActivity Empty = new(0, 0, 0, 0, null);
}

public sealed record BrowserGatewayForm(string? Name, decimal? FeePercent, string? MerchantId, string? Secret, string? Reason,
    string? Password, string? Provider = null)
{
    public override string ToString() => nameof(BrowserGatewayForm);
}

public sealed record ListBrowserGateways(Guid ActorUserId) : IQuery<Result<BrowserGatewayList>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed record SaveBrowserGateway(Guid ActorUserId, Guid? Id, Guid RequestKey, BrowserGatewayForm Input, string? IpAddress)
    : ICommand<Result<BrowserGateway>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed class ListBrowserGatewaysValidator : AbstractValidator<ListBrowserGateways>
{
    public ListBrowserGatewaysValidator() => RuleFor(request => request.ActorUserId).NotEmpty();
}

public sealed class SaveBrowserGatewayValidator : AbstractValidator<SaveBrowserGateway>
{
    public SaveBrowserGatewayValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.RequestKey).NotEmpty();
        RuleFor(request => request.Id).NotEqual(Guid.Empty);
        RuleFor(request => (request.Input.Name ?? string.Empty).Trim()).Length(2, 40);
        RuleFor(request => request.Input.FeePercent).NotNull().InclusiveBetween(0m, 10m)
            .PrecisionScale(4, 2, true);
        RuleFor(request => request.Input.Provider).MaximumLength(40).NotEmpty().When(request => request.Id is null);
        RuleFor(request => request.Input.Provider).Null().When(request => request.Id is not null);
        RuleFor(request => request.Input.MerchantId).MaximumLength(64);
        RuleFor(request => request.Input.Secret).MaximumLength(200);
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(request => request.IpAddress).MaximumLength(64);
    }
}

public sealed record GatewayPresentationChange(Guid ActorUserId, Guid RequestKey, Guid? TargetId, string? Provider,
    string Name, decimal FeePercent, string Reason);
public sealed record GatewayPresentationReplay(GatewayPresentationChange Change, BrowserGateway Response);

public interface IBrowserGatewayStore
{
    Task<IReadOnlyDictionary<string, BrowserGatewayActivity>> ActivityAsync(DateTimeOffset cutoff, CancellationToken ct);
    Task LockAsync(CancellationToken ct);
    Task<GatewayPresentationReplay?> ReplayAsync(Guid actorUserId, Guid requestKey, CancellationToken ct);
    void Record(GatewayPresentationChange change, BrowserGateway response, string? previousName, decimal? previousFee,
        DateTimeOffset at, string? ipAddress);
}

public sealed class BrowserGatewayAdminHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation,
    IGatewaySettingsStore settings, IBrowserGatewayStore store, IPaymentGatewayRegistry gateways, TimeProvider clock)
    : IQueryHandler<ListBrowserGateways, Result<BrowserGatewayList>>, ICommandHandler<SaveBrowserGateway, Result<BrowserGateway>>
{
    private static readonly Error ForbiddenRole = new("FORBIDDEN_ROLE", "Only a global administrator can manage gateways.", ErrorKind.Forbidden);
    private static readonly Error EnvCredentials = new("GATEWAY_CREDENTIALS_ENV_MANAGED",
        "Gateway credentials are managed by the deployment environment.", ErrorKind.Validation);

    public async ValueTask<Result<BrowserGatewayList>> Handle(ListBrowserGateways request, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { CityId: null }) return ForbiddenRole;

        var rows = await settings.ListAsync(cancellationToken);
        var activity = await store.ActivityAsync(clock.GetUtcNow().AddDays(-1), cancellationToken);
        var defaultId = DefaultId(rows);
        var providers = gateways.All.OrderBy(gateway => gateway.Kind, StringComparer.Ordinal)
            .Select(gateway => new BrowserGatewayProvider(gateway.Kind, Label(gateway.Kind))).ToArray();
        return new BrowserGatewayList(rows.Select(row => Project(row, defaultId, activity)).ToArray(), providers);
    }

    public async ValueTask<Result<BrowserGateway>> Handle(SaveBrowserGateway request, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { CityId: null }) return ForbiddenRole;

        var input = request.Input;
        if (!string.IsNullOrEmpty(input.MerchantId) || !string.IsNullOrEmpty(input.Secret)) return EnvCredentials;

        var confirmed = await confirmation.VerifyAsync(request.ActorUserId, input.Password!, cancellationToken);
        if (confirmed.IsFailure) return confirmed.Error;

        var change = new GatewayPresentationChange(request.ActorUserId, request.RequestKey, request.Id, input.Provider,
            input.Name!.Trim(), input.FeePercent!.Value, input.Reason!.Trim());
        await store.LockAsync(cancellationToken);
        if (await store.ReplayAsync(change.ActorUserId, change.RequestKey, cancellationToken) is { } replay)
            return replay.Change == change ? replay.Response : CommonErrors.Conflict;

        var now = clock.GetUtcNow();
        var entity = request.Id is { } id
            ? await EditAsync(id, change, now, cancellationToken)
            : await RegisterAsync(change, now, cancellationToken);
        if (entity.IsFailure) return entity.Error;

        var (row, previousName, previousFee) = entity.Value;
        var rows = await settings.ListAsync(cancellationToken);
        var activity = await store.ActivityAsync(now.AddDays(-1), cancellationToken);
        var response = Project(row, DefaultId(rows), activity);
        store.Record(change, response, previousName, previousFee, now, request.IpAddress);
        return response;
    }

    private async Task<Result<(PaymentGatewaySetting Row, string? Name, decimal? Fee)>> RegisterAsync(
        GatewayPresentationChange change, DateTimeOffset now, CancellationToken ct)
    {
        if (gateways.Find(change.Provider!) is not { } plugin) return PaymentErrors.GatewayKindUnknown;
        if (!plugin.IsConfigured) return PaymentErrors.GatewayNotConfigured;
        if (await settings.KindExistsAsync(plugin.Kind, ct)) return PaymentErrors.GatewayExists;

        var draft = PaymentGatewaySetting.RegisterDraft(plugin.Kind, change.Name, change.FeePercent, now);
        if (draft.IsFailure) return draft.Error;
        settings.Add(draft.Value);
        return (draft.Value, null, null);
    }

    private async Task<Result<(PaymentGatewaySetting Row, string? Name, decimal? Fee)>> EditAsync(Guid id,
        GatewayPresentationChange change, DateTimeOffset now, CancellationToken ct)
    {
        var setting = await settings.FindAsync(id, ct);
        if (setting is null) return CommonErrors.NotFound;

        var previous = (setting, setting.DisplayName, setting.FeePercent);
        setting.EditPresentation(change.Name, change.FeePercent, now);
        return previous;
    }

    private Guid? DefaultId(IReadOnlyList<PaymentGatewaySetting> rows) => rows.FirstOrDefault(IsActive)?.Id;
    private bool IsActive(PaymentGatewaySetting row) => row.Enabled && gateways.Find(row.Kind)?.IsConfigured == true;

    private BrowserGateway Project(PaymentGatewaySetting row, Guid? defaultId,
        IReadOnlyDictionary<string, BrowserGatewayActivity> activity)
    {
        var stats = activity.GetValueOrDefault(row.Kind, BrowserGatewayActivity.Empty);
        var rate = stats.CompletedAttempts == 0 ? (int?)null : (int)(100L * stats.Successes / stats.CompletedAttempts);
        return new(row.Id, row.DisplayName ?? Label(row.Kind), row.Kind, Label(row.Kind),
            row.RequiresConnectionTest ? "TEST" : IsActive(row) ? "ACTIVE" : "OFF", defaultId == row.Id,
            row.FeePercent, gateways.Find(row.Kind)?.IsConfigured == true ? "****" : string.Empty, false,
            stats.Pending + stats.OutstandingRefunds, stats.Pending, rate, stats.LastTxnAt);
    }

    private static string Label(string kind) => kind switch
    {
        GatewayKinds.Zibal => "Zibal",
        GatewayKinds.Zarinpal => "Zarinpal",
        _ => kind,
    };
}
