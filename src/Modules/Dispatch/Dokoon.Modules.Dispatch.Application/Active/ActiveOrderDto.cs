using System.Globalization;
using System.Text.Json.Serialization;
using Dokoon.Modules.Dispatch.Domain.Jobs;
using Dokoon.Modules.Ordering.Contracts;

namespace Dokoon.Modules.Dispatch.Application.Active;

public sealed record ActiveOrderItemDto(Guid Id, int Q, string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Opt);

/// <summary>The assigned order as the courier app shows it: customer contact only while assigned.</summary>
public sealed record ActiveOrderDto(Guid Id, int No, string Stage, string Rest, string RestAddress, string RestPhone,
    string Cust, string CustAddress, string CustPhone,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Note,
    IReadOnlyList<ActiveOrderItemDto> Items, bool Cash, long Due, long Earn);

public static class ActiveOrderMapping
{
    public static ActiveOrderDto ToActiveOrder(this DeliveryJob job, OrderDispatchInfo order)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(order);
        return new ActiveOrderDto(
            order.OrderId,
            int.TryParse(order.Number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0,
            Stage(job.Stage),
            order.RestaurantName,
            order.RestaurantAddress,
            order.RestaurantPhone,
            order.CustomerName,
            order.CustomerAddress,
            order.CustomerPhone,
            order.Note,
            order.Lines.Select(line => new ActiveOrderItemDto(line.LineId, line.Qty, line.Name, line.OptionsText)).ToArray(),
            order.CashOrder,
            order.DueToman,
            job.EarnToman);
    }

    private static string Stage(DeliveryStage? stage) => stage switch
    {
        DeliveryStage.ToRest => "toRest",
        DeliveryStage.Pickup => "pickup",
        DeliveryStage.ToCust => "toCust",
        DeliveryStage.Handover => "handover",
        _ => "done",
    };
}
