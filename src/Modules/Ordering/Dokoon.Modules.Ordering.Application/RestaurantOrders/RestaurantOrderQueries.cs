using System.Text.Json.Serialization;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Catalog.Contracts;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Domain.Orders;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Ordering.Application.RestaurantOrders;

public sealed record CourierRescueAdjustmentDto(string Kind, string Label, long Amount, string Payer, DateTimeOffset At)
{
    public string Type => Kind;
}

public sealed record RestaurantRecipientDto(string Name, string Phone, bool PhoneFull, string? Address);

public sealed record RestaurantOrderItemDto(int Qty, string Name, string OptionsText, long Price);

/// <summary>The restaurant contract's Order: no customer address, only the area and a masked phone.</summary>
public sealed record RestaurantOrderDto
{
    public Guid Id { get; init; }
    public string No { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTimeOffset PlacedAt { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public string CustomerPhoneMasked { get; init; } = string.Empty;
    public string AreaText { get; init; } = string.Empty;
    public IReadOnlyList<RestaurantOrderItemDto> Items { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Note { get; init; }
    public long FoodsTotal { get; init; }
    public string Payment { get; init; } = Order.Cash;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PrepMinutes { get; init; }
    public DateTimeOffset AcceptDeadline { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RejectReason { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Fulfillment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CourierMode { get; init; }
    public string? FulfillmentType => Fulfillment?.ToUpperInvariant();
    public string? DeliveryProvider => OrderFulfillmentText.Provider(CourierMode);
    public RestaurantOrderCourierDto? Courier { get; init; }
    public ProviderChangeDto? ProviderChange { get; init; }
    public IReadOnlyList<CourierRescueAdjustmentDto> Adjustments { get; init; } = [];
    public IReadOnlyList<string> AllowedActions { get; init; } = [];
    public RestaurantRecipientDto Recipient { get; init; } = new("", "", false, null);
    public long DeliveryFee { get; init; }
    public long GrossTotal { get; init; }
}

/// <summary>The restaurant contract types nextCursor as a plain string, so it is omitted at the end.</summary>
public sealed record RestaurantOrderPageDto(IReadOnlyList<RestaurantOrderDto> Items,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NextCursor);

/// <summary>The reply of an order action: the panel refreshes one card from it.</summary>
public sealed record RestaurantOrderActionDto
{
    public Guid Id { get; init; }
    public string Status { get; init; } = string.Empty;
    public int EtaMin { get; init; }
    public int EtaMax { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? PrepMinutes { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? RejectReason { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Fulfillment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? CourierMode { get; init; }
    public string? FulfillmentType => Fulfillment?.ToUpperInvariant();
    public string? DeliveryProvider => OrderFulfillmentText.Provider(CourierMode);

    public static RestaurantOrderActionDto From(AcceptedOrder order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new RestaurantOrderActionDto
        {
            Id = order.Id,
            Status = order.Status.ToRestaurant(),
            EtaMin = order.EtaMin,
            EtaMax = order.EtaMax,
            PrepMinutes = order.PrepMinutes,
            RejectReason = order.RejectReason,
            Fulfillment = order.Fulfillment,
            CourierMode = order.CourierMode,
        };
    }
}

public static class RestaurantOrderText
{
    /// <summary>The option titles of a line, joined with the Persian comma.</summary>
    public static string Options(IEnumerable<OrderOption> options) => string.Join("\u060C ", options.Select(option => option.Title));

    /// <summary>The customer contract status to the restaurant app's short tab names.</summary>
    public static string ToRestaurant(this OrderStatus status) => status switch
    {
        OrderStatus.Placed => "new",
        OrderStatus.Accepted or OrderStatus.Preparing => "prep",
        OrderStatus.Ready => "ready",
        OrderStatus.OnTheWay => "way",
        OrderStatus.Delivered => "done",
        OrderStatus.Rejected => "rejected",
        OrderStatus.Expired => "expired",
        OrderStatus.CanceledByCustomer or OrderStatus.CanceledByAdmin => "cancelled",
        _ => "new",
    };

    public static string MaskPhone(string? phone)
        => phone is { Length: >= 8 } ? phone[..4] + "***" + phone[^4..] : string.Empty;

    public const int AreaTextMaxLength = 40;

    /// <summary>Up to the first comma: the restaurant does not need the customer's full address.</summary>
    public static string Area(string fullText)
    {
        var first = (fullText ?? string.Empty).Split([',', '\u060C'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? string.Empty;
        return first.Length > AreaTextMaxLength ? first[..AreaTextMaxLength] : first;
    }
}

public static class RestaurantOrderMapping
{
    private static bool CanSeeFullRecipient(Order order)
        => order.Fulfillment == Order.Delivery && order.CourierMode == Order.CourierOwn
            && order.Status is OrderStatus.Accepted or OrderStatus.Preparing or OrderStatus.Ready or OrderStatus.OnTheWay;

    private static List<string> AllowedActions(Order order)
    {
        var actions = new List<string>();
        if (order.Status == OrderStatus.Placed)
        {
            actions.AddRange(["accept", "reject"]);
        }

        if (order.Status == OrderStatus.Preparing)
        {
            actions.AddRange(["extend", "reject"]);
            if (order.CourierMode != Order.CourierOwn)
            {
                actions.Add("ready");
            }
        }

        if (order.CanShipOwnCourier())
        {
            actions.Add("ship");
        }

        if (order.Status == OrderStatus.Ready)
        {
            if (order.Fulfillment == Order.Pickup)
            {
                actions.Add("deliver");
            }
            else if (order.CourierMode == Order.CourierLoghmechi && order.CourierUserId is not null)
            {
                actions.Add("handover");
            }
        }

        if (order.Status == OrderStatus.OnTheWay && order.CourierMode == Order.CourierOwn)
        {
            actions.Add("deliver");
        }

        if (!order.Status.IsTerminal() && order.CourierUserId is not null && order.CourierMode == Order.CourierLoghmechi)
        {
            actions.Add("call_courier");
        }

        if (CanSeeFullRecipient(order))
        {
            actions.Add("call_customer");
        }

        if (order.CanRequestLoghmechiCourier())
        {
            actions.Add("request_loghmechi_courier");
        }

        return actions;
    }

    public static RestaurantOrderDto ToDto(this Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new RestaurantOrderDto
        {
            Id = order.Id,
            No = order.Number,
            Status = order.Status.ToRestaurant(),
            PlacedAt = order.PlacedAt,
            CustomerName = order.RecipientName,
            CustomerPhoneMasked = RestaurantOrderText.MaskPhone(order.RecipientPhone),
            AreaText = RestaurantOrderText.Area(order.Address?.FullText ?? string.Empty),
            Items = order.Lines.Select(line => new RestaurantOrderItemDto(line.Qty, line.Title,
                RestaurantOrderText.Options(line.Options), line.Total)).ToArray(),
            Note = order.Note,
            FoodsTotal = order.ItemsTotal,
            Payment = order.PayMethod,
            PrepMinutes = order.PrepMinutes,
            AcceptDeadline = order.AcceptDeadline,
            RejectReason = order.RejectReasonLabel,
            Fulfillment = order.Fulfillment,
            CourierMode = order.CourierMode,
            ProviderChange = ProviderChangeDto.FromOrder(order),
            Adjustments = order.Status == OrderStatus.Delivered && order.CourierRescueDiff > 0 && order.CourierChangedAt is { } changedAt
                ? [new CourierRescueAdjustmentDto("COURIER_RESCUE_DIFF", FinanceLabels.CourierRescueDiff, -order.CourierRescueDiff, "RESTAURANT", changedAt)] : [],
            AllowedActions = AllowedActions(order),
            DeliveryFee = order.DeliveryFee,
            GrossTotal = order.ItemsTotal + order.DeliveryFee,
            Recipient = new RestaurantRecipientDto(order.RecipientName,
                CanSeeFullRecipient(order) ? order.RecipientPhone : RestaurantOrderText.MaskPhone(order.RecipientPhone),
                CanSeeFullRecipient(order),
                order.Fulfillment == Order.Pickup ? null : CanSeeFullRecipient(order)
                    ? order.Address?.FullText : RestaurantOrderText.Area(order.Address?.FullText ?? string.Empty)),
            Courier = order.CourierMode == Order.CourierOwn
                ? new RestaurantOrderCourierDto(null, Order.CourierOwn, false)
                : order.CourierUserId is null
                    ? null
                    : new RestaurantOrderCourierDto(order.CourierName ?? string.Empty,
                        order.CourierStage ?? Order.StageToRest, order.Status != OrderStatus.Delivered),
        };
    }
}

public static class OrderingTime
{
    /// <summary>Restaurant local time. Windows has no IANA database, so the id is translated there.</summary>
    public static TimeZoneInfo Tehran { get; } = TimeZoneInfo.FindSystemTimeZoneById(
        OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");

    public static DateTimeOffset StartOfDay(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, Tehran.GetUtcOffset(local)).ToUniversalTime();
    }
}

public sealed record ListRestaurantOrdersQuery(Guid ManagerId, string Tab, PageRequest Page, DateOnly? From = null,
    DateOnly? To = null) : IQuery<Result<RestaurantOrderPageDto>>;

public sealed class ListRestaurantOrdersQueryValidator : AbstractValidator<ListRestaurantOrdersQuery>
{
    public const int MaxHistoryDays = 92;

    public ListRestaurantOrdersQueryValidator()
    {
        RuleFor(query => query.ManagerId).NotEmpty();
        RuleFor(query => query.Tab).Must(tab => tab is "new" or "prep" or "ready_or_way" or "history");
        RuleFor(query => query.Page).NotNull().SetValidator(new PageRequestValidator());
        RuleFor(query => query.From).Null().When(query => query.Tab != "history")
            .WithMessage("Date filters are only for history.");
        RuleFor(query => query.To).Null().When(query => query.Tab != "history")
            .WithMessage("Date filters are only for history.");
        RuleFor(query => query.To).Must((query, to) => to is null || query.From is null || to >= query.From)
            .WithMessage("The date range is invalid.");
        RuleFor(query => query.To).Must((query, to) => to is null || query.From is null || to.Value.DayNumber - query.From.Value.DayNumber <= MaxHistoryDays)
            .WithMessage("The date range is at most 92 days.");
    }
}

public sealed class ListRestaurantOrdersHandler(IRestaurantCatalog catalog, IRestaurantOrderStore orders)
    : IQueryHandler<ListRestaurantOrdersQuery, Result<RestaurantOrderPageDto>>
{
    public async ValueTask<Result<RestaurantOrderPageDto>> Handle(ListRestaurantOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var restaurantId = await catalog.RestaurantOfManagerAsync(query.ManagerId, cancellationToken);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden;
        }

        var after = CursorCodec.TryDecode(query.Page.Cursor, out var position) ? position : (CursorPosition?)null;
        var from = query.Tab == "history" && query.From is { } start ? OrderingTime.StartOfDay(start) : (DateTimeOffset?)null;
        var to = query.Tab == "history" && query.To is { } end ? OrderingTime.StartOfDay(end.AddDays(1)) : (DateTimeOffset?)null;
        var rows = await orders.ListAsync(restaurantId.Value, query.Tab, after, from, to, query.Page.Limit + 1, cancellationToken);
        var page = rows.Take(query.Page.Limit).ToArray();
        var next = rows.Count > query.Page.Limit && page.Length > 0
            ? CursorCodec.Encode(new CursorPosition(page[^1].PlacedAt, page[^1].Id))
            : null;
        return new RestaurantOrderPageDto(page.Select(order => order.ToDto()).ToArray(), next);
    }
}

public sealed record GetRestaurantOrderQuery(Guid ManagerId, Guid OrderId) : IQuery<Result<RestaurantOrderDto>>;

public sealed class GetRestaurantOrderQueryValidator : AbstractValidator<GetRestaurantOrderQuery>
{
    public GetRestaurantOrderQueryValidator()
    {
        RuleFor(query => query.ManagerId).NotEmpty();
        RuleFor(query => query.OrderId).NotEmpty();
    }
}

public sealed class GetRestaurantOrderHandler(IRestaurantCatalog catalog, IRestaurantOrderStore orders)
    : IQueryHandler<GetRestaurantOrderQuery, Result<RestaurantOrderDto>>
{
    public async ValueTask<Result<RestaurantOrderDto>> Handle(GetRestaurantOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var restaurantId = await catalog.RestaurantOfManagerAsync(query.ManagerId, cancellationToken);
        if (restaurantId is null)
        {
            return CommonErrors.Forbidden;
        }

        var order = await orders.FindOwnedAsync(query.OrderId, restaurantId.Value, cancellationToken);
        return order is null ? CommonErrors.NotFound : order.ToDto();
    }
}

public sealed record RestaurantOrderCourierDto(string? Name, string StatusText, bool CanCall);
