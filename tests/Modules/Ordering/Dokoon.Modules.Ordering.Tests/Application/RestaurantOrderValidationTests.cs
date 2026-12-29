using Dokoon.Modules.Ordering.Application.RestaurantOrders;

namespace Dokoon.Modules.Ordering.Tests.Application;

public sealed class RestaurantOrderValidationTests
{
    public static TheoryData<string, bool> ReasonIds => new()
    {
        { "", false },
        { " ", false },
        { new string('a', 65), false },
        { new string('a', 64), true },
        { "out_of_range", true },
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
    public void Reject_requires_a_reason_id_that_fits_the_order(string reasonId, bool valid)
        => new RejectOrderCommandValidator().Validate(new RejectOrderCommand(Ids.New(), Ids.New(), reasonId))
            .IsValid.ShouldBe(valid);

    [Theory]
    [MemberData(nameof(ReasonIds))]
    public void Cancel_preparing_requires_a_reason_id_that_fits_the_order(string reasonId, bool valid)
        => new CancelPreparingOrderCommandValidator().Validate(new CancelPreparingOrderCommand(Ids.New(), Ids.New(), reasonId))
            .IsValid.ShouldBe(valid);
}
