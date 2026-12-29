using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Support.Application;

public sealed record Shift(string From, string To);
public sealed record DayHours(int Day, Shift[] Ranges);
public sealed record Hours(DayHours[] Days, string Timezone, DateOnly[] Holidays);
public sealed record Faq(string Q, string A);
public sealed record Rejection(string Id, string Label, string[] AppliesTo, string? Fault);
public sealed record SupportOptions(string? Phone, string? RestaurantPriorityPhone, Hours? WorkingHours,
    int ActiveOrderGraceMinutes, FileRules Attachments, Dictionary<string, ReasonDto[]> Reasons,
    Faq[]? RestaurantFaq = null, Rejection[]? RejectReasons = null, Faq[]? CourierFaq = null)
{
    private static readonly string[] Roles = ["CUSTOMER", "RESTAURANT", "COURIER"];

    public static SupportOptions Defaults() => new(null, null, null, 15, new(3, 5242880, ["image/jpeg", "image/png", "image/webp"]),
        Roles.ToDictionary(r => r, r => global::Dokoon.Modules.Support.Application.Reasons.For(r), StringComparer.Ordinal));
}

public interface ISupportSettings
{
    Task<SupportOptions> ReadAsync(CancellationToken ct);
    Task LockForWriteAsync(CancellationToken ct);
    Task SaveAsync(Guid actor, string reason, SupportOptions settings, CancellationToken ct);
}

public sealed record AdminSettingsQuery(Guid ActorUserId) : IAdminRequest, IQuery<Result<SupportOptions>>
{
    public string Permission => InboxQuery.Manage;
}

public sealed record SaveSettingsCommand(Guid ActorUserId, SupportOptions Settings, string Reason, string Password)
    : IAdminRequest, ICommand<Result<SupportOptions>>
{
    public string Permission => InboxQuery.Manage;
    public override string ToString() => nameof(SaveSettingsCommand);
}

public sealed class AdminSettingsValidator : AbstractValidator<AdminSettingsQuery>
{
    public AdminSettingsValidator() => RuleFor(x => x.ActorUserId).NotEmpty();
}

public sealed class SaveSettingsValidator : AbstractValidator<SaveSettingsCommand>
{
    public SaveSettingsValidator()
    {
        RuleFor(x => x.ActorUserId).NotEmpty();
        RuleFor(x => x.Reason).Must(reason => reason is not null && reason.Trim().Length is >= 10 and <= 500);
        RuleFor(x => x.Password).Length(1, 128).NotNull();
        RuleFor(x => x.Settings).NotNull();
        When(x => x.Settings is not null, () =>
        {
            RuleFor(x => x.Settings.Phone).Matches(@"\A0[0-9]{2,10}\z");
            RuleFor(x => x.Settings.RestaurantPriorityPhone).Matches(@"\A0[0-9]{2,10}\z");
            RuleFor(x => x.Settings.ActiveOrderGraceMinutes).InclusiveBetween(0, 240);
            RuleFor(x => x.Settings.Attachments).Must(x => x is { MaxCount: >= 0 and <= 10, MaxBytes: > 0 and <= 5242880, Types.Count: <= 3 }
                && x.Types.All(type => type is "image/jpeg" or "image/png" or "image/webp"));
            RuleFor(x => x.Settings.Reasons).Must(ValidReasons);
            RuleFor(x => x.Settings.RestaurantFaq).Must(ValidFaq);
            RuleFor(x => x.Settings.CourierFaq).Must(ValidFaq);
            RuleFor(x => x.Settings.RejectReasons).Must(list => list is null || (list.Length <= 100 &&
                list.All(x => x is { Id.Length: > 0 and <= 64, Label.Length: > 0 and <= 200, AppliesTo.Length: > 0 and <= 2 }
                    && x.AppliesTo.All(v => v is "DELIVERY" or "PICKUP") && x.Fault is null or "CUSTOMER" or "RESTAURANT" or "LOGHMECHI" or "NONE")));
            RuleFor(x => x.Settings.WorkingHours).Must(h => h is null || (h is { Days.Length: <= 7, Timezone.Length: > 0 and <= 80, Holidays.Length: <= 366 }
                && h.Days.All(d => d is { Day: >= 0 and <= 6, Ranges.Length: <= 24 } &&
                    d.Ranges.All(s => s is not null && ValidTime(s.From) && ValidTime(s.To)))
                && h.Days.Select(d => d.Day).Distinct().Count() == h.Days.Length));
        });
    }

    private static bool ValidFaq(Faq[]? list) => list is null || (list.Length <= 100 &&
        list.All(x => x is { Q.Length: > 0 and <= 200, A.Length: > 0 and <= 2000 }));

    private static bool ValidTime(string text) => TimeOnly.TryParseExact(text, "HH:mm",
        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _);

    private static bool ValidReasons(Dictionary<string, ReasonDto[]> groups)
        => groups is { Count: 3 } && groups.All(pair => pair.Key is "CUSTOMER" or "RESTAURANT" or "COURIER"
            && pair.Value is { Length: > 0 and <= 100 }
            && pair.Value.All(r => r is { Code.Length: > 0 and <= 40, Label.Length: > 0 and <= 60 }
                && r.Code.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_'))
            && pair.Value.Select(r => r.Code).Distinct(StringComparer.Ordinal).Count() == pair.Value.Length);
}

public sealed class AdminSettingsHandler(IAdminCityScope scope, ISupportSettings settings, ICitySupportPhoneReader phones)
    : IQueryHandler<AdminSettingsQuery, Result<SupportOptions>>
{
    public async ValueTask<Result<SupportOptions>> Handle(AdminSettingsQuery request, CancellationToken cancellationToken)
    {
        var assignment = await scope.GetAsync(request.ActorUserId, cancellationToken);
        if (assignment is null) return CommonErrors.Forbidden;

        var saved = await settings.ReadAsync(cancellationToken);
        return assignment.CityId is { } city && await phones.GetSupportPhoneAsync(city, cancellationToken) is { } phone
            ? saved with { Phone = phone }
            : saved;
    }
}

public sealed class SaveSettingsHandler(IAdminCityScope scope, IAdminRiskConfirmation risk, ISupportSettings settings)
    : ICommandHandler<SaveSettingsCommand, Result<SupportOptions>>
{
    public async ValueTask<Result<SupportOptions>> Handle(SaveSettingsCommand request, CancellationToken cancellationToken)
    {
        if (await scope.GetAsync(request.ActorUserId, cancellationToken) is not { CityId: null }) return CommonErrors.Forbidden;
        var confirmation = await risk.VerifyAsync(request.ActorUserId, request.Password, cancellationToken);
        if (confirmation.IsFailure) return confirmation.Error;
        await settings.LockForWriteAsync(cancellationToken);
        var old = await settings.ReadAsync(cancellationToken);
        foreach (var pair in old.Reasons)
        {
            if (pair.Value.Any(r => !request.Settings.Reasons[pair.Key].Any(item => item.Code == r.Code))) return CommonErrors.Conflict;
        }
        // A panel that does not know the courier list yet must not erase it.
        var saved = request.Settings with { CourierFaq = request.Settings.CourierFaq ?? old.CourierFaq };
        await settings.SaveAsync(request.ActorUserId, request.Reason.Trim(), saved, cancellationToken);
        return saved;
    }
}
