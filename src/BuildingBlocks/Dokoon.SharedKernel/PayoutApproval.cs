namespace Dokoon.SharedKernel;

public static class PayoutApproval
{
    public const long DefaultThreshold = 50_000_000;

    public static readonly Error SecondApproverRequired = new("SECOND_APPROVER_REQUIRED",
        "A different administrator must confirm this payout.", ErrorKind.Conflict);

    public static bool RequiresSecond(long amount, long threshold, Guid? firstApprover)
        => amount >= threshold || firstApprover is not null;
}
