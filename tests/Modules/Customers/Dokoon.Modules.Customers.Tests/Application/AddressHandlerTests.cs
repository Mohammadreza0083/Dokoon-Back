using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Specifications;
using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Application.Addresses;
using Dokoon.Modules.Customers.Domain;
using Dokoon.Modules.Customers.Domain.Addresses;
using Dokoon.Modules.Geo.Contracts;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Customers.Tests.Application;

/// <summary>E3 T3 (B-20): address handlers against fakes.</summary>
public sealed class AddressHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Ids.New();
    private static readonly Guid CityId = Ids.New();
    private readonly IAddressRepository _addresses = Substitute.For<IAddressRepository>();
    private readonly IServiceAreaQuery _zones = Substitute.For<IServiceAreaQuery>();
    private readonly FakeTimeProvider _clock = new(Now);

    public AddressHandlerTests()
    {
        _zones.CityAtAsync(Arg.Is<GeoPoint>(p => p.Lat == 35.7 && p.Lng == 51.4), Arg.Any<CancellationToken>()).Returns(CityId);
    }

    private static AddressInput Input(double lat = 35.7, double lng = 51.4, string phone = "09121234567")
        => new("Home", "Valiasr St", "12", null, new LatLngDto(lat, lng), "Sara", phone);

    private static Address Stored(Guid owner)
        => Address.Create(owner, new AddressDetails("Home", "Valiasr St", null, null, GeoPoint.Create(35.7, 51.4).Value, "Sara",
            PhoneNumber.Create("09121234567").Value), CityId, Now.AddDays(-1));

    private CreateAddressCommandHandler Creator() => new(_addresses, _zones, _clock);

    [Fact]
    public async Task Creating_inside_a_zone_saves_the_serving_city_and_answers_in_zone()
    {
        var result = await Creator().Handle(new CreateAddressCommand(UserId, Input()), CancellationToken.None);

        result.Value.InZone.ShouldBeTrue();
        result.Value.Location.ShouldBe(new LatLngDto(35.7, 51.4));
        _addresses.Received(1).Add(Arg.Is<Address>(a => a.UserId == UserId && a.CityId == CityId));
    }

    [Fact]
    public async Task Creating_outside_every_zone_is_out_of_zone()
    {
        var result = await Creator().Handle(new CreateAddressCommand(UserId, Input(lat: 10, lng: 10)), CancellationToken.None);

        result.Error.ShouldBe(CustomerErrors.OutOfZone);
        _addresses.DidNotReceive().Add(Arg.Any<Address>());
    }

    [Fact]
    public async Task The_twenty_first_address_is_refused()
    {
        _addresses.CountLiveAsync(UserId, Arg.Any<CancellationToken>()).Returns(Address.MaxPerCustomer);

        var result = await Creator().Handle(new CreateAddressCommand(UserId, Input()), CancellationToken.None);

        result.Error.ShouldBe(CustomerErrors.AddressLimitReached);
        _addresses.DidNotReceive().Add(Arg.Any<Address>());
    }

    [Fact]
    public async Task The_owner_is_locked_before_the_addresses_are_counted()
    {
        await Creator().Handle(new CreateAddressCommand(UserId, Input()), CancellationToken.None);

        Received.InOrder(() =>
        {
            _addresses.LockOwnerAsync(UserId, Arg.Any<CancellationToken>());
            _addresses.CountLiveAsync(UserId, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task A_recipient_phone_with_persian_digits_is_normalized()
    {
        var result = await Creator().Handle(new CreateAddressCommand(UserId, Input(phone: "\u06F0\u06F9\u06F1\u06F2\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7")), CancellationToken.None);

        result.Value.RecipientPhone.ShouldBe("09121234567");
    }

    [Fact]
    public async Task An_invalid_recipient_phone_is_refused()
        => (await Creator().Handle(new CreateAddressCommand(UserId, Input(phone: "12345")), CancellationToken.None))
            .Error.Code.ShouldBe("PHONE_INVALID");

    [Fact]
    public async Task Updating_another_customers_address_is_not_found()
    {
        _addresses.ListAsync(Arg.Any<Specification<Address>>(), Arg.Any<CancellationToken>()).Returns([]);

        var result = await new UpdateAddressCommandHandler(_addresses, _zones, _clock)
            .Handle(new UpdateAddressCommand(UserId, Ids.New(), Input()), CancellationToken.None);

        result.Error.Kind.ShouldBe(ErrorKind.NotFound);
    }

    [Fact]
    public async Task Updating_reads_through_the_owner_spec()
    {
        var mine = Stored(UserId);
        _addresses.ListAsync(Arg.Any<Specification<Address>>(), Arg.Any<CancellationToken>()).Returns([mine]);

        await new UpdateAddressCommandHandler(_addresses, _zones, _clock)
            .Handle(new UpdateAddressCommand(UserId, mine.Id, Input()), CancellationToken.None);

        await _addresses.Received().ListAsync(Arg.Is<Specification<Address>>(s => s is OwnedAddressSpec), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Moving_an_address_out_of_every_zone_is_refused()
    {
        var mine = Stored(UserId);
        _addresses.ListAsync(Arg.Any<Specification<Address>>(), Arg.Any<CancellationToken>()).Returns([mine]);

        var result = await new UpdateAddressCommandHandler(_addresses, _zones, _clock)
            .Handle(new UpdateAddressCommand(UserId, mine.Id, Input(lat: 10, lng: 10)), CancellationToken.None);

        result.Error.ShouldBe(CustomerErrors.OutOfZone);
        mine.Lat.ShouldBe(35.7);
    }

    [Fact]
    public async Task Deleting_another_customers_address_is_not_found()
    {
        _addresses.ListAsync(Arg.Any<Specification<Address>>(), Arg.Any<CancellationToken>()).Returns([]);

        var result = await new DeleteAddressCommandHandler(_addresses, _clock).Handle(new DeleteAddressCommand(UserId, Ids.New()), CancellationToken.None);

        result.Error.Kind.ShouldBe(ErrorKind.NotFound);
    }

    [Fact]
    public async Task Deleting_my_address_soft_deletes_it()
    {
        var mine = Stored(UserId);
        _addresses.ListAsync(Arg.Any<Specification<Address>>(), Arg.Any<CancellationToken>()).Returns([mine]);

        (await new DeleteAddressCommandHandler(_addresses, _clock).Handle(new DeleteAddressCommand(UserId, mine.Id), CancellationToken.None))
            .IsSuccess.ShouldBeTrue();

        mine.DeletedAt.ShouldBe(Now);
    }

    [Fact]
    public async Task In_zone_is_computed_when_read_not_when_saved()
    {
        var mine = Stored(UserId);
        _addresses.ListAsync(Arg.Any<Specification<Address>>(), Arg.Any<CancellationToken>()).Returns([mine]);
        _zones.CityAtAsync(Arg.Any<GeoPoint>(), Arg.Any<CancellationToken>()).Returns((Guid?)null); // the zone was switched off

        var page = await new ListAddressesQueryHandler(_addresses, _zones)
            .Handle(new ListAddressesQuery(UserId, new PageRequest(null, 20)), CancellationToken.None);

        page.Value.Items.ShouldHaveSingleItem().InZone.ShouldBeFalse();
        page.Value.NextCursor.ShouldBeNull();
    }
}

/// <summary>E3 T3: input rules. Real code, green from the start.</summary>
public sealed class AddressValidatorTests
{
    private static AddressInput Valid() => new("Home", "Valiasr St", null, null, new LatLngDto(35.7, 51.4), "Sara", "09121234567");

    [Fact]
    public void A_complete_input_is_valid() => new AddressInputValidator().Validate(Valid()).IsValid.ShouldBeTrue();

    [Fact]
    public void Missing_required_fields_are_refused()
    {
        var validator = new AddressInputValidator();

        validator.Validate(Valid() with { Title = " " }).IsValid.ShouldBeFalse();
        validator.Validate(Valid() with { FullText = null }).IsValid.ShouldBeFalse();
        validator.Validate(Valid() with { Location = null }).IsValid.ShouldBeFalse();
        validator.Validate(Valid() with { RecipientName = "" }).IsValid.ShouldBeFalse();
        validator.Validate(Valid() with { RecipientPhone = null }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Lengths_are_capped()
    {
        var validator = new AddressInputValidator();

        validator.Validate(Valid() with { Title = new string('a', 41) }).IsValid.ShouldBeFalse();
        validator.Validate(Valid() with { FullText = new string('a', 301) }).IsValid.ShouldBeFalse();
        validator.Validate(Valid() with { Title = new string('a', 40), FullText = new string('a', 300) }).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(91, 0)]
    [InlineData(0, 181)]
    [InlineData(-91, 0)]
    public void Coordinates_out_of_range_are_refused(double lat, double lng)
        => new AddressInputValidator().Validate(Valid() with { Location = new LatLngDto(lat, lng) }).IsValid.ShouldBeFalse();

    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public void The_page_size_is_1_to_50(int limit)
        => new ListAddressesQueryValidator().Validate(new ListAddressesQuery(Ids.New(), new PageRequest(null, limit))).IsValid.ShouldBeFalse();
}
