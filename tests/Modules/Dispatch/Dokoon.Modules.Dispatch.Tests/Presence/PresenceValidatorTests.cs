using Dokoon.Modules.Dispatch.Application.Presence;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Dispatch.Tests.Presence;

public sealed class PresenceValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
    private readonly ReportLocationCommandValidator _validator = new(new FakeTimeProvider(Now));

    [Theory]
    [InlineData(-90.01, 0, nameof(ReportLocationCommand.Lat))]
    [InlineData(90.01, 0, nameof(ReportLocationCommand.Lat))]
    [InlineData(0, -180.01, nameof(ReportLocationCommand.Lng))]
    [InlineData(0, 180.01, nameof(ReportLocationCommand.Lng))]
    [InlineData(-90, -180, null)]
    [InlineData(90, 180, null)]
    public void Coordinates_must_be_within_inclusive_bounds(double lat, double lng, string? invalidField)
    {
        var result = _validator.Validate(new ReportLocationCommand(lat, lng, Now));

        result.IsValid.ShouldBe(invalidField is null);
        if (invalidField is not null)
        {
            result.Errors.ShouldContain(error => error.PropertyName == invalidField);
        }
    }

    [Theory]
    [InlineData(-301, false)]
    [InlineData(-300, true)]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void At_must_be_within_five_minutes_behind_and_thirty_seconds_ahead(int seconds, bool valid)
    {
        var result = _validator.Validate(new ReportLocationCommand(35, 51, Now.AddSeconds(seconds)));

        result.IsValid.ShouldBe(valid);
        if (!valid)
        {
            result.Errors.ShouldContain(error => error.PropertyName == nameof(ReportLocationCommand.At));
        }
    }

    [Fact]
    public void At_may_be_omitted()
        => _validator.Validate(new ReportLocationCommand(35, 51, null)).IsValid.ShouldBeTrue();
}
