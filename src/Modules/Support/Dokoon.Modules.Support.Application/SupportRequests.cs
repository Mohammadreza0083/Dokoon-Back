using Dokoon.Modules.Support.Domain;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Support.Application;

public sealed record ConsentCommand(Guid UserId, bool Performance, bool Analytics) : ICommand<Result>;
public sealed class ConsentValidator : AbstractValidator<ConsentCommand>
{
    public ConsentValidator() => RuleFor(x => x.UserId).NotEmpty();
}

public sealed class ConsentHandler(ISupportStore store, TimeProvider clock) : ICommandHandler<ConsentCommand, Result>
{
    public async ValueTask<Result> Handle(ConsentCommand request, CancellationToken cancellationToken)
    {
        await store.SetConsentAsync(new(request.UserId, request.Performance, request.Analytics, clock.GetUtcNow()), cancellationToken);
        return Result.Success();
    }
}

public sealed record PartnerExtra(string? Business, string? Address, string? Vehicle, string? Area);
public sealed record ApplyCommand(string Kind, string Name, string Phone, string CityId, PartnerExtra? Extra) : ICommand<Result>;
public sealed class ApplyValidator : AbstractValidator<ApplyCommand>
{
    public ApplyValidator()
    {
        RuleFor(x => x.Kind).Must(x => x is "restaurant" or "courier");
        RuleFor(x => x.Name).NotEmpty().Length(2, 60);
        RuleFor(x => x.CityId).NotEmpty().MaximumLength(128);
        RuleFor(x => x.Phone).NotEmpty().Matches(@"\A09[0-9]{9}\z");
        RuleFor(x => x.Extra).NotNull();
        When(x => x.Extra is not null && x.Kind == "restaurant", () =>
        {
            RuleFor(x => x.Extra!.Business).NotEmpty().Length(2, 60);
            RuleFor(x => x.Extra!.Address).NotEmpty().Length(5, 300);
            RuleFor(x => x.Extra!.Vehicle).Null();
            RuleFor(x => x.Extra!.Area).Null();
        });
        When(x => x.Extra is not null && x.Kind == "courier", () =>
        {
            RuleFor(x => x.Extra!.Vehicle).Must(x => x is "\u0645\u0648\u062A\u0648\u0631\u0633\u06CC\u06A9\u0644\u062A" or "\u062E\u0648\u062F\u0631\u0648" or "\u062F\u0648\u0686\u0631\u062E\u0647");
            RuleFor(x => x.Extra!.Area).NotEmpty().Length(2, 120);
            RuleFor(x => x.Extra!.Business).Null();
            RuleFor(x => x.Extra!.Address).Null();
        });
    }
}

public sealed class ApplyHandler(ISupportStore store, TimeProvider clock) : ICommandHandler<ApplyCommand, Result>
{
    public async ValueTask<Result> Handle(ApplyCommand request, CancellationToken cancellationToken)
    {
        var extra = request.Extra!;
        var row = new PartnerRequest(Ids.New(), request.Kind, request.Name, request.Phone, request.CityId,
            extra.Business ?? extra.Vehicle!, extra.Address ?? extra.Area!, clock.GetUtcNow());
        return await store.ApplyAsync(row, cancellationToken) ? Result.Success() : CommonErrors.RateLimited;
    }
}

public sealed record FileRules(int MaxCount, int MaxBytes, IReadOnlyList<string> Types);
public sealed record SettingsDto(string? Phone, Hours? WorkingHours, int ActiveOrderGraceMinutes, FileRules Attachments, string? RestaurantPriorityPhone, Faq[]? Faqs);
public sealed record SettingsQuery(bool Restaurant = false) : IQuery<Result<SettingsDto>>;
public sealed class SettingsQueryValidator : AbstractValidator<SettingsQuery>
{
    public SettingsQueryValidator() => RuleFor(x => x.Restaurant).NotNull();
}

public sealed class SettingsHandler(ISupportSettings settings) : IQueryHandler<SettingsQuery, Result<SettingsDto>>
{
    public async ValueTask<Result<SettingsDto>> Handle(SettingsQuery request, CancellationToken cancellationToken)
    {
        var row = await settings.ReadAsync(cancellationToken);
        return new SettingsDto(row.Phone, row.WorkingHours, row.ActiveOrderGraceMinutes, row.Attachments,
            request.Restaurant ? row.RestaurantPriorityPhone : null, request.Restaurant ? row.RestaurantFaq : null);
    }
}

public sealed record FaqQuery(string Role) : IQuery<Result<Faq[]>>;
public sealed class FaqQueryValidator : AbstractValidator<FaqQuery>
{
    public FaqQueryValidator() => RuleFor(x => x.Role).Must(x => x is "RESTAURANT" or "COURIER");
}

/// <summary>The questions an administrator wrote for one partner app; empty until they are written.</summary>
public sealed class FaqHandler(ISupportSettings settings) : IQueryHandler<FaqQuery, Result<Faq[]>>
{
    public async ValueTask<Result<Faq[]>> Handle(FaqQuery request, CancellationToken cancellationToken)
    {
        var row = await settings.ReadAsync(cancellationToken);
        return (request.Role == "COURIER" ? row.CourierFaq : row.RestaurantFaq) ?? [];
    }
}

public sealed record ReasonDto(string Code, string Label, bool OrderRequired = false, bool Active = true);
public sealed record ReasonsQuery(string Role) : IQuery<Result<ReasonDto[]>>;
public sealed class ReasonsValidator : AbstractValidator<ReasonsQuery>
{
    public ReasonsValidator() => RuleFor(x => x.Role).Must(x => x is "CUSTOMER" or "RESTAURANT" or "COURIER");
}

public sealed class ReasonsHandler(ISupportSettings settings) : IQueryHandler<ReasonsQuery, Result<ReasonDto[]>>
{
    public async ValueTask<Result<ReasonDto[]>> Handle(ReasonsQuery request, CancellationToken cancellationToken)
        => (await settings.ReadAsync(cancellationToken)).Reasons[request.Role].Where(r => r.Active).ToArray();
}

internal static class Reasons
{
    /// <summary>"Order cancel request" in Persian.</summary>
    public static readonly ReasonDto CancelRequest = new(Ticket.CancelRequest,
        "\u062F\u0631\u062E\u0648\u0627\u0633\u062A \u0644\u063A\u0648 \u0633\u0641\u0627\u0631\u0634", true);

    public static ReasonDto[] For(string role) => role switch
    {
        "CUSTOMER" => [CancelRequest, new("late", "Late order", true), new("missing_or_wrong", "Missing or wrong item", true),
            new("quality", "Quality", true), new("payment_refund", "Payment or refund"), new("other", "Other")],
        "RESTAURANT" => [new("order", "Order", true), new("finance", "Finance"), new("menu", "Menu"), new("other", "Other")],
        _ => [new("order", "Order", true), new("earnings", "Earnings"), new("account", "Account"), new("other", "Other")],
    };
}
