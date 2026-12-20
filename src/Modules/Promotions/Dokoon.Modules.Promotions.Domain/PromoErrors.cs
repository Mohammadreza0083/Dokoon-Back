using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Domain;

public static class PromoErrors
{
    public static readonly Error NotReservable =
        new("PROMO_NOT_RESERVABLE", "The promotion can no longer be reserved.", ErrorKind.Conflict);
}
