using Dokoon.Modules.Ordering.Application.CustomerOrders;

namespace Dokoon.Modules.Ordering.Tests.Application;

public sealed class CustomerOrderValidationTests
{
    [Theory]
    [InlineData("mistake", true)]
    [InlineData("too_slow", true)]
    [InlineData("change", true)]
    [InlineData("other", true)]
    [InlineData("wrong", false)]
    [InlineData("", false)]
    public void Cancellation_reason_must_be_known(string reason, bool valid)
        => new CancelOrderCommandValidator().Validate(new CancelOrderCommand(Ids.New(), Ids.New(), reason))
            .IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void Cancellation_text_is_limited_to_300_characters(int count, bool valid)
        => new CancelOrderCommandValidator().Validate(new CancelOrderCommand(Ids.New(), Ids.New(), "other", new string('x', count)))
            .IsValid.ShouldBe(valid);

    [Theory]
    [InlineData("missing", true)]
    [InlineData("wrong", true)]
    [InlineData("late", true)]
    [InlineData("quality", true)]
    [InlineData("other", true)]
    [InlineData("unknown", false)]
    public void Report_type_must_be_known(string typeId, bool valid)
        => new ReportOrderCommandValidator().Validate(new ReportOrderCommand(Ids.New(), Ids.New(), typeId, "Missing side", []))
            .IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void Rating_text_is_limited_to_500_characters(int count, bool valid)
        => new RateOrderCommandValidator().Validate(new RateOrderCommand(Ids.New(), Ids.New(), 5, Text: new string('x', count)))
            .IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(500, true)]
    [InlineData(501, false)]
    public void Report_text_must_be_between_3_and_500_characters(int count, bool valid)
        => new ReportOrderCommandValidator().Validate(new ReportOrderCommand(Ids.New(), Ids.New(), "missing", new string('x', count), []))
            .IsValid.ShouldBe(valid);

    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void A_report_may_have_at_most_three_photos(int count, bool valid)
    {
        var photos = Enumerable.Range(0, count).Select(_ => Ids.New()).ToArray();
        new ReportOrderCommandValidator().Validate(new ReportOrderCommand(Ids.New(), Ids.New(), "missing", "Missing side", photos))
            .IsValid.ShouldBe(valid);
    }

    [Theory]
    [InlineData(0, null, false)]
    [InlineData(1, null, true)]
    [InlineData(5, null, true)]
    [InlineData(6, null, false)]
    [InlineData(5, 0, false)]
    [InlineData(5, 1, true)]
    [InlineData(5, 5, true)]
    [InlineData(5, 6, false)]
    public void Restaurant_and_optional_courier_stars_must_be_between_1_and_5(int restaurant, int? courier, bool valid)
        => new RateOrderCommandValidator().Validate(new RateOrderCommand(Ids.New(), Ids.New(), restaurant, courier))
            .IsValid.ShouldBe(valid);
}
