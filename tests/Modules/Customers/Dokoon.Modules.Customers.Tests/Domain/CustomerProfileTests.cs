using Dokoon.Modules.Customers.Domain;
using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Identity.Contracts;

namespace Dokoon.Modules.Customers.Tests.Domain;

/// <summary>E3 T2 (B-19): the customer profile, settings and push devices.</summary>
public sealed class CustomerProfileTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Ids.New();

    private static CustomerProfile NewProfile(string code = "K7M2Q9XA") => CustomerProfile.Create(UserId, code, Now);

    [Fact]
    public void A_new_profile_belongs_to_the_user_and_has_only_its_code()
    {
        var profile = NewProfile();

        profile.Id.ShouldBe(UserId);
        profile.ReferralCode.ShouldBe("K7M2Q9XA");
        profile.Name.ShouldBeNull();
        profile.CityId.ShouldBeNull();
        profile.ReferredBy.ShouldBeNull();
        profile.CreatedAt.ShouldBe(Now);
        profile.IsDeleted.ShouldBeFalse();
    }

    [Theory]
    [InlineData("Sara", "Sara")]
    [InlineData("  Sara Ahmadi  ", "Sara Ahmadi")]
    [InlineData("\u0633\u0627\u0631\u0627", "\u0633\u0627\u0631\u0627")]
    public void A_valid_name_is_stored_trimmed(string input, string stored)
    {
        var profile = NewProfile();

        profile.Rename(input).IsSuccess.ShouldBeTrue();

        profile.Name.ShouldBe(stored);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_name_is_refused(string input)
    {
        var profile = NewProfile();

        profile.Rename(input).Error.ShouldBe(CustomerErrors.NameInvalid);
        profile.Name.ShouldBeNull();
    }

    [Fact]
    public void A_name_longer_than_60_characters_is_refused()
    {
        NewProfile().Rename(new string('a', 61)).Error.ShouldBe(CustomerErrors.NameInvalid);
        NewProfile().Rename(new string('a', 60)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Moving_to_a_city_sets_it()
    {
        var profile = NewProfile();
        var city = Ids.New();

        profile.MoveTo(city);

        profile.CityId.ShouldBe(city);
    }

    [Fact]
    public void A_temporary_order_block_stops_at_its_expiry()
    {
        var profile = NewProfile();
        var expiresAt = Now.AddHours(1);

        profile.ChangeOrderBlock(true, expiresAt, Now).IsSuccess.ShouldBeTrue();

        profile.CanPlaceOrder(Now).ShouldBeFalse();
        profile.CanPlaceOrder(expiresAt).ShouldBeTrue();
    }

    [Fact]
    public void An_indefinite_order_block_can_be_reversed()
    {
        var profile = NewProfile();

        profile.ChangeOrderBlock(true, null, Now).IsSuccess.ShouldBeTrue();
        profile.CanPlaceOrder(Now.AddYears(1)).ShouldBeFalse();

        profile.ChangeOrderBlock(false, null, Now).IsSuccess.ShouldBeTrue();
        profile.CanPlaceOrder(Now).ShouldBeTrue();
    }

    [Fact]
    public void An_expired_block_request_leaves_the_profile_unchanged()
    {
        var profile = NewProfile();

        profile.ChangeOrderBlock(true, Now, Now).IsFailure.ShouldBeTrue();
        profile.CanPlaceOrder(Now).ShouldBeTrue();
    }

    [Fact]
    public void Referral_can_be_set_once_and_only_before_first_order()
    {
        var profile = NewProfile();

        profile.UseReferral("ABCD2345", hasOrdered: false).IsSuccess.ShouldBeTrue();
        profile.ReferredBy.ShouldBe("ABCD2345");

        profile.UseReferral("WXYZ6789", hasOrdered: false).Error.ShouldBe(CustomerErrors.ReferralLocked);
        profile.ReferredBy.ShouldBe("ABCD2345");

        NewProfile().UseReferral("ABCD2345", hasOrdered: true).Error.ShouldBe(CustomerErrors.ReferralLocked);
    }

    [Theory]
    [InlineData("K7M2Q9XA")]
    [InlineData("k7m2q9xa")]
    public void The_customers_own_code_is_refused(string code)
        => NewProfile().UseReferral(code, hasOrdered: false).Error.ShouldBe(CustomerErrors.ReferralInvalid);

    [Fact]
    public void Referral_codes_are_stored_upper_case()
    {
        var profile = NewProfile();

        profile.UseReferral("abcd2345", hasOrdered: false);

        profile.ReferredBy.ShouldBe("ABCD2345");
    }

    [Fact]
    public void Deleting_marks_the_time_and_asks_identity_to_end_every_session()
    {
        var profile = NewProfile();

        profile.Delete(Now.AddHours(1));

        profile.IsDeleted.ShouldBeTrue();
        profile.DeletedAt.ShouldBe(Now.AddHours(1));
        var raised = profile.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<SubjectSuspended>();
        raised.UserId.ShouldBe(UserId);
        raised.Reason.ShouldBe(SuspensionReasons.AccountDeleted);
        raised.OccurredAt.ShouldBe(Now.AddHours(1));
        raised.EventId.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public void Deleting_twice_keeps_the_first_time_and_raises_once()
    {
        var profile = NewProfile();
        profile.Delete(Now);

        profile.Delete(Now.AddDays(1));

        profile.DeletedAt.ShouldBe(Now);
        profile.DomainEvents.Count.ShouldBe(1);
    }

    [Fact]
    public void Deleted_account_data_is_anonymized_after_30_days_only()
    {
        var profile = NewProfile();
        profile.Rename("Sara");
        profile.MoveTo(Ids.New());
        profile.Delete(Now);

        profile.TryAnonymize(Now.AddDays(30).AddTicks(-1)).ShouldBeFalse();
        profile.Name.ShouldBe("Sara");

        profile.TryAnonymize(Now.AddDays(30)).ShouldBeTrue();
        profile.Name.ShouldBeNull();
        profile.CityId.ShouldBeNull();
        profile.AnonymizedAt.ShouldBe(Now.AddDays(30));

        profile.TryAnonymize(Now.AddDays(40)).ShouldBeFalse(); // already done
        profile.AnonymizedAt.ShouldBe(Now.AddDays(30));
    }

    [Fact]
    public void A_live_profile_is_never_anonymized()
        => NewProfile().TryAnonymize(Now.AddYears(5)).ShouldBeFalse();

    [Fact]
    public void Settings_default_to_orders_and_promos_on_and_news_off()
    {
        var settings = CustomerSettings.Default(UserId);

        settings.Id.ShouldBe(UserId);
        settings.NotifyOrders.ShouldBeTrue();
        settings.NotifyPromos.ShouldBeTrue();
        settings.NotifyNews.ShouldBeFalse();
    }

    [Fact]
    public void Settings_are_replaced_as_a_whole()
    {
        var settings = CustomerSettings.Default(UserId);

        settings.Replace(notifyOrders: false, notifyPromos: false, notifyNews: true);

        settings.NotifyOrders.ShouldBeFalse();
        settings.NotifyPromos.ShouldBeFalse();
        settings.NotifyNews.ShouldBeTrue();
    }

    [Fact]
    public void A_registered_device_keeps_only_the_hash_and_the_cipher()
    {
        var device = PushDevice.Register(UserId, PushChannels.Fcm, PushPlatforms.Android, "hash-1", "cipher-1", Now);

        device.Id.ShouldNotBe(Guid.Empty);
        device.UserId.ShouldBe(UserId);
        device.Channel.ShouldBe("fcm");
        device.Platform.ShouldBe("android");
        device.TokenHash.ShouldBe("hash-1");
        device.TokenCipher.ShouldBe("cipher-1");
        device.CreatedAt.ShouldBe(Now);
        device.LastSeenAt.ShouldBe(Now);
    }

    [Fact]
    public void Refreshing_a_device_moves_it_to_the_caller_and_updates_last_seen()
    {
        var device = PushDevice.Register(UserId, PushChannels.Fcm, null, "hash-1", "cipher-1", Now);
        var other = Ids.New();

        device.Refresh(other, PushChannels.WebPush, PushPlatforms.Web, Now.AddHours(2));

        device.UserId.ShouldBe(other);
        device.Channel.ShouldBe("webpush");
        device.Platform.ShouldBe("web");
        device.LastSeenAt.ShouldBe(Now.AddHours(2));
        device.CreatedAt.ShouldBe(Now);
    }
}
