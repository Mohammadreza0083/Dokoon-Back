using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Payments;
using Dokoon.Modules.Payments.Domain.Gateways;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Payments.Application.Gateways;

public sealed record BrowserGatewayTestResult(bool Ok, int? LatencyMs, string Message);

public sealed record BrowserGatewayConfirm(string? Reason, string? Password)
{
    public override string ToString() => nameof(BrowserGatewayConfirm);
}

public sealed record BrowserGatewayStatusForm(string? Status, string? Reason, string? Password)
{
    public override string ToString() => nameof(BrowserGatewayStatusForm);
}

/// <summary>Calls the provider, so no transaction is held; the outcome is one atomic save at the end.</summary>
public sealed record TestBrowserGateway(Guid ActorUserId, Guid Id, string? IpAddress)
    : ICommand<Result<BrowserGatewayTestResult>>, IAdminRequest, INonTransactionalCommand
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed record ChangeBrowserGatewayStatus(Guid ActorUserId, Guid Id, Guid RequestKey, BrowserGatewayStatusForm Input,
    string? IpAddress) : ICommand<Result<BrowserGateway>>, IAdminRequest
{
    public const string Active = "ACTIVE";
    public const string Off = "OFF";

    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed record MakeBrowserGatewayDefault(Guid ActorUserId, Guid Id, Guid RequestKey, BrowserGatewayConfirm Input,
    string? IpAddress) : ICommand<Result<BrowserGateway>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed record ArchiveBrowserGateway(Guid ActorUserId, Guid Id, Guid RequestKey, BrowserGatewayConfirm Input,
    string? IpAddress) : ICommand<Result<Unit>>, IAdminRequest
{
    public string Permission => GatewayAdminPolicy.Manage;
}

public sealed class TestBrowserGatewayValidator : AbstractValidator<TestBrowserGateway>
{
    public TestBrowserGatewayValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
        RuleFor(request => request.IpAddress).MaximumLength(64);
    }
}

public sealed class ChangeBrowserGatewayStatusValidator : AbstractValidator<ChangeBrowserGatewayStatus>
{
    public ChangeBrowserGatewayStatusValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
        RuleFor(request => request.RequestKey).NotEmpty();
        RuleFor(request => request.Input.Status)
            .Must(status => status is ChangeBrowserGatewayStatus.Active or ChangeBrowserGatewayStatus.Off);
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(request => request.IpAddress).MaximumLength(64);
    }
}

public sealed class MakeBrowserGatewayDefaultValidator : AbstractValidator<MakeBrowserGatewayDefault>
{
    public MakeBrowserGatewayDefaultValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
        RuleFor(request => request.RequestKey).NotEmpty();
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(request => request.IpAddress).MaximumLength(64);
    }
}

public sealed class ArchiveBrowserGatewayValidator : AbstractValidator<ArchiveBrowserGateway>
{
    public ArchiveBrowserGatewayValidator()
    {
        RuleFor(request => request.ActorUserId).NotEmpty();
        RuleFor(request => request.Id).NotEmpty();
        RuleFor(request => request.RequestKey).NotEmpty();
        RuleFor(request => (request.Input.Reason ?? string.Empty).Trim()).Length(10, 500);
        RuleFor(request => request.Input.Password).NotEmpty().MaximumLength(128);
        RuleFor(request => request.IpAddress).MaximumLength(64);
    }
}

public enum GatewayAction { TestPassed, TestFailed, Activate, Deactivate, MakeDefault, Archive }

public sealed record GatewayActionChange(Guid ActorUserId, Guid RequestKey, Guid GatewayId, GatewayAction Action, string? Reason);

/// <summary>The first result of a request key; an archive has no response body.</summary>
public sealed record GatewayActionReplay(GatewayActionChange Change, BrowserGateway? Response);

public interface IBrowserGatewayActionStore
{
    /// <summary>Tracked gateways in routing order. Call it only under <see cref="IBrowserGatewayStore.LockAsync"/>.</summary>
    Task<IReadOnlyList<PaymentGatewaySetting>> ListForUpdateAsync(CancellationToken ct);

    Task<GatewayActionReplay?> ReplayAsync(Guid actorUserId, Guid requestKey, CancellationToken ct);

    /// <summary>Clears the stored default first, so the unique default index never sees two.</summary>
    Task ReleaseDefaultAsync(CancellationToken ct);

    void Record(GatewayActionChange change, BrowserGateway? response, string previousStatus, DateTimeOffset at, string? ipAddress);

    /// <summary>
    /// Saves the outcome with its audit row in one transaction under the gateway lock.
    /// Null <paramref name="credential"/> records a failure. False when the gateway is gone.
    /// </summary>
    Task<bool> SaveTestAsync(GatewayActionChange change, string? credential, string previousStatus, DateTimeOffset at,
        string? ipAddress, CancellationToken ct);
}

public sealed class TestBrowserGatewayHandler(IAdminCityScope scopes, IGatewaySettingsStore settings,
    IBrowserGatewayActionStore actions, IPaymentGatewayRegistry gateways, IPaymentSettings payments, TimeProvider clock)
    : ICommandHandler<TestBrowserGateway, Result<BrowserGatewayTestResult>>
{
    /// <summary>10,000 toman (owner decision 36). The started attempt is never paid and simply lapses.</summary>
    private const long ProbeAmountRial = 100_000;

    public async ValueTask<Result<BrowserGatewayTestResult>> Handle(TestBrowserGateway request, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(request.ActorUserId, cancellationToken) is not { CityId: null })
            return BrowserGatewayAdminHandler.ForbiddenRole;

        var row = (await settings.ListAsync(cancellationToken)).FirstOrDefault(setting => setting.Id == request.Id);
        if (row is null) return CommonErrors.NotFound;

        var plugin = gateways.Find(row.Kind);
        var credential = plugin?.CredentialFingerprint;
        var outcome = await ProbeAsync(plugin, credential, cancellationToken);

        var change = new GatewayActionChange(request.ActorUserId, Ids.New(), row.Id,
            outcome.Ok ? GatewayAction.TestPassed : GatewayAction.TestFailed, null);
        var saved = await actions.SaveTestAsync(change, outcome.Ok ? credential : null,
            GatewayDirectory.Status(row, gateways), clock.GetUtcNow(), request.IpAddress, cancellationToken);
        return saved ? outcome : CommonErrors.NotFound;
    }

    private async Task<BrowserGatewayTestResult> ProbeAsync(IPaymentGateway? plugin, string? credential, CancellationToken ct)
    {
        if (plugin is null || !plugin.IsConfigured) return new(false, null, "\u06A9\u0644\u06CC\u062F \u0627\u06CC\u0646 \u062F\u0631\u06AF\u0627\u0647 \u0631\u0648\u06CC \u0633\u0631\u0648\u0631 \u062A\u0646\u0638\u06CC\u0645 \u0646\u0634\u062F\u0647 \u0627\u0633\u062A.");
        if (string.IsNullOrEmpty(credential)) return new(false, null, "\u0627\u06CC\u0646 \u062F\u0631\u06AF\u0627\u0647 \u062A\u0633\u062A \u0627\u062A\u0635\u0627\u0644 \u0646\u062F\u0627\u0631\u062F.");
        if (payments.CallbackBaseUrl is not { Length: > 0 } callbackBase)
            return new(false, null, "\u0622\u062F\u0631\u0633 \u0628\u0627\u0632\u06AF\u0634\u062A \u067E\u0631\u062F\u0627\u062E\u062A \u0631\u0648\u06CC \u0633\u0631\u0648\u0631 \u062A\u0646\u0638\u06CC\u0645 \u0646\u0634\u062F\u0647 \u0627\u0633\u062A.");

        var startedAt = clock.GetTimestamp();
        var result = await plugin.StartAsync(new GatewayStartRequest(Ids.New(), ProbeAmountRial,
            new Uri($"{callbackBase.TrimEnd('/')}/v1/payments/callback/{plugin.Kind}"), null), ct);
        var latency = (int)clock.GetElapsedTime(startedAt).TotalMilliseconds;
        return result.IsSuccess
            ? new(true, latency, "\u0627\u062A\u0635\u0627\u0644 \u0628\u0631\u0642\u0631\u0627\u0631 \u0627\u0633\u062A.")
            : new(false, latency, "\u062F\u0631\u06AF\u0627\u0647 \u062A\u0633\u062A \u0627\u062A\u0635\u0627\u0644 \u0631\u0627 \u0646\u067E\u0630\u06CC\u0631\u0641\u062A.");
    }
}

public sealed class BrowserGatewayActionHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation,
    IBrowserGatewayStore store, IBrowserGatewayActionStore actions, IPaymentGatewayRegistry gateways, TimeProvider clock)
    : ICommandHandler<ChangeBrowserGatewayStatus, Result<BrowserGateway>>,
      ICommandHandler<MakeBrowserGatewayDefault, Result<BrowserGateway>>,
      ICommandHandler<ArchiveBrowserGateway, Result<Unit>>
{
    public async ValueTask<Result<BrowserGateway>> Handle(ChangeBrowserGatewayStatus request, CancellationToken cancellationToken)
    {
        var action = request.Input.Status == ChangeBrowserGatewayStatus.Active ? GatewayAction.Activate : GatewayAction.Deactivate;
        return Shown(await ApplyAsync(Change(request.ActorUserId, request.RequestKey, request.Id, action, request.Input.Reason),
            request.Input.Password!, request.IpAddress, cancellationToken));
    }

    public async ValueTask<Result<BrowserGateway>> Handle(MakeBrowserGatewayDefault request, CancellationToken cancellationToken)
        => Shown(await ApplyAsync(Change(request.ActorUserId, request.RequestKey, request.Id, GatewayAction.MakeDefault,
            request.Input.Reason), request.Input.Password!, request.IpAddress, cancellationToken));

    public async ValueTask<Result<Unit>> Handle(ArchiveBrowserGateway request, CancellationToken cancellationToken)
    {
        var result = await ApplyAsync(Change(request.ActorUserId, request.RequestKey, request.Id, GatewayAction.Archive,
            request.Input.Reason), request.Input.Password!, request.IpAddress, cancellationToken);
        return result.IsSuccess ? Unit.Value : result.Error;
    }

    private static GatewayActionChange Change(Guid actor, Guid key, Guid id, GatewayAction action, string? reason)
        => new(actor, key, id, action, reason!.Trim());

    private static Result<BrowserGateway> Shown(Result<GatewayActionReplay> result)
        => result.IsSuccess ? result.Value.Response! : result.Error;

    private async Task<Result<GatewayActionReplay>> ApplyAsync(GatewayActionChange change, string password, string? ipAddress,
        CancellationToken ct)
    {
        if (await scopes.GetAsync(change.ActorUserId, ct) is not { CityId: null }) return BrowserGatewayAdminHandler.ForbiddenRole;
        var confirmed = await confirmation.VerifyAsync(change.ActorUserId, password, ct);
        if (confirmed.IsFailure) return confirmed.Error;

        await store.LockAsync(ct);
        if (await actions.ReplayAsync(change.ActorUserId, change.RequestKey, ct) is { } replay)
            return replay.Change == change ? replay : CommonErrors.Conflict;

        var rows = await actions.ListForUpdateAsync(ct);
        var row = rows.FirstOrDefault(setting => setting.Id == change.GatewayId);
        if (row is null) return CommonErrors.NotFound;

        var now = clock.GetUtcNow();
        var previousStatus = GatewayDirectory.Status(row, gateways);
        var activity = await store.ActivityAsync(now.AddDays(-1), ct);
        var applied = Apply(change.Action, row, rows, activity, now);
        if (applied.IsFailure) return applied.Error;

        var defaultId = change.Action == GatewayAction.MakeDefault ? row.Id : GatewayDirectory.DefaultId(rows, gateways);
        await MarkDefaultAsync(rows, defaultId, ct);
        var response = change.Action == GatewayAction.Archive ? null
            : GatewayDirectory.Project(row, defaultId, activity, gateways);
        actions.Record(change, response, previousStatus, now, ipAddress);
        row.RecordAction(change.ActorUserId, GatewayAdminPolicy.AuditCode(change.Action), now);
        return new GatewayActionReplay(change, response);
    }

    private Result Apply(GatewayAction action, PaymentGatewaySetting row, IReadOnlyList<PaymentGatewaySetting> rows,
        IReadOnlyDictionary<string, BrowserGatewayActivity> activity, DateTimeOffset now)
    {
        switch (action)
        {
            case GatewayAction.Activate:
                return row.Activate(gateways.Find(row.Kind)?.CredentialFingerprint, now);
            case GatewayAction.MakeDefault:
                return GatewayDirectory.IsActive(row, gateways) ? Result.Success() : PaymentGatewaySetting.NotActive;
        }

        if (GatewayDirectory.IsProtected(row, rows, gateways)) return PaymentGatewaySetting.LastDefault;
        if (action == GatewayAction.Deactivate)
        {
            row.Disable(now);
            return Result.Success();
        }

        var inFlight = GatewayDirectory.InFlight(activity.GetValueOrDefault(row.Kind, BrowserGatewayActivity.Empty));
        if (inFlight > 0) return PaymentGatewaySetting.InFlight(inFlight);
        row.Archive(now);
        return Result.Success();
    }

    /// <summary>Stores the effective default, so a later priority change cannot move it.</summary>
    private async Task MarkDefaultAsync(IReadOnlyList<PaymentGatewaySetting> rows, Guid? defaultId, CancellationToken ct)
    {
        if (defaultId is null || rows.Any(row => row.Id == defaultId && row.IsDefault)) return;

        await actions.ReleaseDefaultAsync(ct);
        foreach (var row in rows) row.SetDefault(row.Id == defaultId);
    }
}
