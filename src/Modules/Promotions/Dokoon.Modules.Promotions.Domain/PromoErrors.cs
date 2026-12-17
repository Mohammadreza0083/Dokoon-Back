using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Domain;

public static class PromoErrors
{
    public static readonly Error Invalid = Ineligible("PROMO_INVALID");
    public static readonly Error NotStarted = Ineligible("PROMO_NOT_STARTED");
    public static readonly Error Expired = Ineligible("PROMO_EXPIRED");
    public static readonly Error NotApplicable = Ineligible("PROMO_NOT_APPLICABLE");
    public static readonly Error FirstOrderOnly = Ineligible("PROMO_FIRST_ORDER_ONLY");
    public static readonly Error MinimumOrder = Ineligible("PROMO_MIN_ORDER");
    public static readonly Error Exhausted = Ineligible("PROMO_EXHAUSTED");
    public static readonly Error UserLimit = Ineligible("PROMO_USER_LIMIT");

    public static readonly Error NotReservable =
        new("PROMO_NOT_RESERVABLE", "The promotion can no longer be reserved.", ErrorKind.Conflict);

    private static Error Ineligible(string code) => new(code, "The promotion does not apply.", ErrorKind.Validation);
}
