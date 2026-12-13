using Dokoon.Modules.Dispatch.Domain;
using Dokoon.Modules.Dispatch.Infrastructure;

namespace Dokoon.Modules.Dispatch.Tests;

public sealed class DispatchOptionsTests
{
    private readonly DispatchOptionsValidator _validator = new();

    [Fact]
    public void Defaults_are_valid()
    {
        var options = new DispatchOptions();

        options.OfferTtlSeconds.ShouldBe(180);
        _validator.Validate(null, options).Succeeded.ShouldBeTrue();
    }

    [Fact]
    public void Max_radius_cannot_be_less_than_initial_radius()
        => _validator.Validate(null, new DispatchOptions { MaxRadiusKm = 2 }).Failed.ShouldBeTrue();

    [Fact]
    public void Offer_ttl_cannot_be_ten_seconds()
        => _validator.Validate(null, new DispatchOptions { OfferTtlSeconds = 10 }).Failed.ShouldBeTrue();
}
