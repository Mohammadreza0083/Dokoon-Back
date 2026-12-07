using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.Modules.Customers.Application.Addresses;
using Dokoon.Modules.Customers.Domain.Addresses;

namespace Dokoon.Modules.Customers.Tests.Domain;

/// <summary>E3 T3 (B-20): the address aggregate and its owner-only specifications.</summary>
public sealed class AddressTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Ids.New();
    private static readonly Guid CityId = Ids.New();

    private static AddressDetails Details(string title = " Home ", string? plaque = " 12 ", string? unit = "  ")
        => new(title, " Valiasr St, alley 3 ", plaque, unit, GeoPoint.Create(35.7, 51.4).Value, " Sara ", PhoneNumber.Create("09121234567").Value);

    [Fact]
    public void Creating_trims_texts_and_turns_blank_optionals_into_null()
    {
        var address = Address.Create(UserId, Details(), CityId, Now);

        address.Id.ShouldNotBe(Guid.Empty);
        address.UserId.ShouldBe(UserId);
        address.Title.ShouldBe("Home");
        address.FullText.ShouldBe("Valiasr St, alley 3");
        address.Plaque.ShouldBe("12");
        address.Unit.ShouldBeNull();
        address.RecipientName.ShouldBe("Sara");
        address.RecipientPhone.ShouldBe("09121234567");
        address.CityId.ShouldBe(CityId);
        address.CreatedAt.ShouldBe(Now);
        address.UpdatedAt.ShouldBe(Now);
        address.IsDeleted.ShouldBeFalse();
    }

    [Fact]
    public void Latitude_and_longitude_are_not_swapped()
    {
        var address = Address.Create(UserId, Details(), CityId, Now);

        address.Lat.ShouldBe(35.7);
        address.Lng.ShouldBe(51.4);
        address.Location.ShouldBe(GeoPoint.Create(35.7, 51.4).Value);
    }

    [Fact]
    public void Updating_replaces_every_field_and_the_city_and_keeps_the_creation_time()
    {
        var address = Address.Create(UserId, Details(), CityId, Now);
        var otherCity = Ids.New();

        address.Update(Details(title: "Work", plaque: null, unit: "4"), otherCity, Now.AddHours(1));

        address.Title.ShouldBe("Work");
        address.Plaque.ShouldBeNull();
        address.Unit.ShouldBe("4");
        address.CityId.ShouldBe(otherCity);
        address.CreatedAt.ShouldBe(Now);
        address.UpdatedAt.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void Deleting_is_soft_and_idempotent()
    {
        var address = Address.Create(UserId, Details(), CityId, Now);

        address.Delete(Now.AddHours(1));
        address.Delete(Now.AddHours(2));

        address.IsDeleted.ShouldBeTrue();
        address.DeletedAt.ShouldBe(Now.AddHours(1));
    }

    [Fact]
    public void The_owned_address_spec_matches_only_the_owners_live_address()
    {
        var mine = Address.Create(UserId, Details(), CityId, Now);
        var theirs = Address.Create(Ids.New(), Details(), CityId, Now);
        var deleted = Address.Create(UserId, Details(), CityId, Now);
        deleted.Delete(Now);

        new OwnedAddressSpec(UserId, mine.Id).IsSatisfiedBy(mine).ShouldBeTrue();
        new OwnedAddressSpec(UserId, theirs.Id).IsSatisfiedBy(theirs).ShouldBeFalse();
        new OwnedAddressSpec(UserId, deleted.Id).IsSatisfiedBy(deleted).ShouldBeFalse();
        new OwnedAddressSpec(UserId, mine.Id).Take.ShouldBe(1);
    }

    [Fact]
    public void The_owned_list_spec_pages_newest_first_and_reads_one_extra_row()
    {
        var spec = new OwnedAddressesSpec(UserId, new PageRequest(null, 5));

        spec.Take.ShouldBe(6);
        spec.Ordering.Count.ShouldBe(2);
        spec.Ordering.ShouldAllBe(o => o.Descending);
        spec.IsSatisfiedBy(Address.Create(Ids.New(), Details(), CityId, Now)).ShouldBeFalse();
        spec.IsSatisfiedBy(Address.Create(UserId, Details(), CityId, Now)).ShouldBeTrue();
    }
}
