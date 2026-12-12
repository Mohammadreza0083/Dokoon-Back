// TDD skeleton (E7)
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Dispatch.Domain;

public static class DispatchErrors
{
    public static readonly Error CourierNotAllowed = new("COURIER_NOT_ALLOWED", "The courier cannot work.", ErrorKind.Forbidden);
    public static readonly Error ActiveOrder = new("ACTIVE_ORDER", "The courier has an active order.", ErrorKind.Conflict);
    public static readonly Error NotOnline = new("NOT_ONLINE", "The courier is offline.", ErrorKind.Conflict);
    public static readonly Error OfferUnavailable = new("OFFER_UNAVAILABLE", "The offer is unavailable.", ErrorKind.Conflict);
    public static readonly Error AlreadyBusy = new("ALREADY_BUSY", "The courier is already busy.", ErrorKind.Conflict);
    public static readonly Error StageInvalid = new("STAGE_INVALID", "The delivery stage is invalid.", ErrorKind.Conflict);
    public static readonly Error OrderNotReady = new("ORDER_NOT_READY", "The order is not ready.", ErrorKind.Conflict);
    public static readonly Error ChecklistIncomplete = new("CHECKLIST_INCOMPLETE", "The checklist is incomplete.", ErrorKind.Validation);
    public static readonly Error WithdrawNotAllowed = new("WITHDRAW_NOT_ALLOWED", "The courier cannot withdraw at this stage.", ErrorKind.Conflict);
    public static readonly Error CashRequired = new("CASH_REQUIRED", "The cash amount is required.", ErrorKind.Validation);
}
