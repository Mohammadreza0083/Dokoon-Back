using Dokoon.Modules.Ordering.Application.RestaurantOrders;

namespace Dokoon.Modules.Ordering.Tests.Application;

public sealed class RestaurantOrderValidationTests
{
    public static TheoryData<string, bool> ReasonIds => new()
    {
        { "", false },
        { "bad-id", false },
        { "00000000-0000-0000-0000-000000000000", false },
        { "0192ab0c-52e2-7432-b3ba-6d3dbdf0d857", true },
    };

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void Prep_minutes_must_be_between_5_and_120(int minutes, bool valid)
        => new AcceptOrderCommandValidator().Validate(new AcceptOrderCommand(Ids.New(), Ids.New(), minutes))
            .IsValid.ShouldBe(valid);

    [Theory]
    [MemberData(nameof(ReasonIds))]
    public void Reject_requires_a_nonempty_guid_reason(string reasonId, bool valid)
        => new RejectOrderCommandValidator().Validate(new RejectOrderCommand(Ids.New(), Ids.New(), reasonId))
            .IsValid.ShouldBe(valid);

    [Theory]
    [MemberData(nameof(ReasonIds))]
    public void Cancel_preparing_requires_a_nonempty_guid_reason(string reasonId, bool valid)
        => new CancelPreparingOrderCommandValidator().Validate(new CancelPreparingOrderCommand(Ids.New(), Ids.New(), reasonId))
            .IsValid.ShouldBe(valid);
}
