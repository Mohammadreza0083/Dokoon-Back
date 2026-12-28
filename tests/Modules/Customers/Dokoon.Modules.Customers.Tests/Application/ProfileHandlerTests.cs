using Dokoon.Modules.Customers.Application.Abstractions;
using Dokoon.Modules.Customers.Application.Deletion;
using Dokoon.Modules.Customers.Application.Devices;
using Dokoon.Modules.Customers.Application.Invite;
using Dokoon.Modules.Customers.Application.Me;
using Dokoon.Modules.Customers.Application.Settings;
using Dokoon.Modules.Customers.Domain;
using Dokoon.Modules.Customers.Domain.Devices;
using Dokoon.Modules.Customers.Domain.Profiles;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Customers.Tests.Application;

/// <summary>E3 T2 (B-19): the /me handlers against fakes.</summary>
public sealed class ProfileHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Ids.New();
    private readonly ICustomerProfileRepository _profiles = Substitute.For<ICustomerProfileRepository>();
    private readonly ICustomerSettingsRepository _settings = Substitute.For<ICustomerSettingsRepository>();
    private readonly IPushDeviceRepository _devices = Substitute.For<IPushDeviceRepository>();
    private readonly IPushTokenProtector _protector = Substitute.For<IPushTokenProtector>();
    private readonly IUserDirectory _users = Substitute.For<IUserDirectory>();
    private readonly ICityDirectory _cities = Substitute.For<ICityDirectory>();
    private readonly ICustomerActivity _activity = Substitute.For<ICustomerActivity>();
    private readonly IInviteTemplate _invite = Substitute.For<IInviteTemplate>();
    private readonly FakeTimeProvider _clock = new(Now);
    private readonly CustomerProfile _profile = CustomerProfile.Create(UserId, "K7M2Q9XA", Now.AddDays(-3));

    public ProfileHandlerTests()
    {
        _profiles.GetOrCreateAsync(UserId, Arg.Any<CancellationToken>()).Returns(_profile);
        _users.PhoneOfAsync(UserId, Arg.Any<CancellationToken>()).Returns("09121234567");
        _activity.UnreadNotificationsAsync(UserId, Arg.Any<CancellationToken>()).Returns(2);
        _activity.ActiveOrdersAsync(UserId, Arg.Any<CancellationToken>()).Returns(1);
        _protector.Hash(Arg.Any<string>()).Returns(c => "h:" + c.Arg<string>().Length);
        _protector.Protect(Arg.Any<string>()).Returns("cipher");
    }

    // ----- GET /me

    [Fact]
    public async Task Get_me_combines_the_profile_the_phone_and_the_counters()
    {
        _profile.Rename("Sara");

        var result = await new GetMeQueryHandler(_profiles, _users, _activity).Handle(new GetMeQuery(UserId), CancellationToken.None);

        result.Value.ShouldBe(new MeDto(UserId, "09121234567", "Sara", null, 2, 1));
    }

    [Fact]
    public async Task Get_me_for_a_deleted_account_is_refused()
    {
        _profile.Delete(Now);

        var result = await new GetMeQueryHandler(_profiles, _users, _activity).Handle(new GetMeQuery(UserId), CancellationToken.None);

        result.Error.ShouldBe(CustomerErrors.AccountDeleted);
    }

    [Fact]
    public async Task Get_me_without_a_live_identity_user_is_refused()
    {
        _users.PhoneOfAsync(UserId, Arg.Any<CancellationToken>()).Returns((string?)null);

        var result = await new GetMeQueryHandler(_profiles, _users, _activity).Handle(new GetMeQuery(UserId), CancellationToken.None);

        result.Error.ShouldBe(CustomerErrors.AccountDeleted);
    }

    // ----- PATCH /me

    private UpdateMeCommandHandler Updater() => new(_profiles, _users, _cities, _activity);

    [Fact]
    public async Task Patch_changes_only_the_given_fields()
    {
        _profile.Rename("Sara");
        var city = Ids.New();
        _cities.IsActiveAsync(city, Arg.Any<CancellationToken>()).Returns(true);

        var result = await Updater().Handle(new UpdateMeCommand(UserId, null, null, city), CancellationToken.None);

        result.Value.Name.ShouldBe("Sara");
        result.Value.CityId.ShouldBe(city);
    }

    [Fact]
    public async Task Patch_with_an_unknown_or_inactive_city_is_refused()
    {
        var result = await Updater().Handle(new UpdateMeCommand(UserId, null, null, Ids.New()), CancellationToken.None);

        result.Error.ShouldBe(CustomerErrors.CityUnknown);
        _profile.CityId.ShouldBeNull();
    }

    [Fact]
    public async Task Patch_with_an_unknown_referral_code_is_refused()
    {
        _profiles.ReferralCodeExistsAsync("ABCD2345", Arg.Any<CancellationToken>()).Returns(false);

        var result = await Updater().Handle(new UpdateMeCommand(UserId, null, "ABCD2345", null), CancellationToken.None);

        result.Error.ShouldBe(CustomerErrors.ReferralInvalid);
    }

    [Fact]
    public async Task Patch_with_a_referral_after_the_first_order_is_refused()
    {
        _profiles.ReferralCodeExistsAsync("ABCD2345", Arg.Any<CancellationToken>()).Returns(true);
        _activity.HasOrderedAsync(UserId, Arg.Any<CancellationToken>()).Returns(true);

        var result = await Updater().Handle(new UpdateMeCommand(UserId, null, "ABCD2345", null), CancellationToken.None);

        result.Error.ShouldBe(CustomerErrors.ReferralLocked);
    }

    [Fact]
    public async Task Patch_with_a_known_referral_before_ordering_is_stored()
    {
        _profiles.ReferralCodeExistsAsync("ABCD2345", Arg.Any<CancellationToken>()).Returns(true);

        var result = await Updater().Handle(new UpdateMeCommand(UserId, "Sara", "ABCD2345", null), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _profile.ReferredBy.ShouldBe("ABCD2345");
        _profile.Name.ShouldBe("Sara");
    }

    [Fact]
    public async Task Patch_on_a_deleted_account_is_refused()
    {
        _profile.Delete(Now);

        var result = await Updater().Handle(new UpdateMeCommand(UserId, "Sara", null, null), CancellationToken.None);

        result.Error.ShouldBe(CustomerErrors.AccountDeleted);
    }

    // ----- DELETE /me

    [Fact]
    public async Task Delete_soft_deletes_the_profile_and_is_idempotent()
    {
        var handler = new DeleteAccountCommandHandler(_profiles, _clock);

        (await handler.Handle(new DeleteAccountCommand(UserId), CancellationToken.None)).IsSuccess.ShouldBeTrue();
        _clock.Advance(TimeSpan.FromMinutes(1));
        (await handler.Handle(new DeleteAccountCommand(UserId), CancellationToken.None)).IsSuccess.ShouldBeTrue();

        _profile.DeletedAt.ShouldBe(Now);
        _profile.DomainEvents.Count.ShouldBe(1);
    }

    // ----- settings

    [Fact]
    public async Task Settings_are_read_and_replaced()
    {
        var stored = CustomerSettings.Default(UserId);
        _settings.GetOrCreateAsync(UserId, Arg.Any<CancellationToken>()).Returns(stored);

        (await new GetSettingsQueryHandler(_settings).Handle(new GetSettingsQuery(UserId), CancellationToken.None))
            .Value.ShouldBe(new SettingsDto(true, true, false));
        var updated = await new UpdateSettingsCommandHandler(_settings)
            .Handle(new UpdateSettingsCommand(UserId, false, true, true), CancellationToken.None);

        updated.Value.ShouldBe(new SettingsDto(false, true, true));
        stored.NotifyOrders.ShouldBeFalse();
    }

    // ----- devices

    private RegisterDeviceCommandHandler DeviceHandler() => new(_devices, _protector, _clock);

    [Fact]
    public async Task A_new_token_is_stored_hashed_and_encrypted()
    {
        _devices.ForUserAsync(UserId, Arg.Any<CancellationToken>()).Returns([]);

        var result = await DeviceHandler().Handle(new RegisterDeviceCommand(UserId, "fcm", "plain-token", "android"), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _devices.Received(1).Add(Arg.Is<PushDevice>(d =>
            d.UserId == UserId && d.TokenHash == "h:11" && d.TokenCipher == "cipher" && !d.TokenCipher.Contains("plain-token")));
    }

    [Fact]
    public async Task A_known_token_is_refreshed_not_duplicated()
    {
        var existing = PushDevice.Register(Ids.New(), "fcm", null, "h:11", "old", Now.AddDays(-1));
        _devices.FindByTokenHashAsync("h:11", Arg.Any<CancellationToken>()).Returns(existing);

        await DeviceHandler().Handle(new RegisterDeviceCommand(UserId, "fcm", "plain-token", null), CancellationToken.None);

        _devices.DidNotReceive().Add(Arg.Any<PushDevice>());
        existing.UserId.ShouldBe(UserId);
        existing.LastSeenAt.ShouldBe(Now);
    }

    [Fact]
    public async Task The_eleventh_device_replaces_the_least_recently_seen()
    {
        var owned = Enumerable.Range(0, PushDevice.MaxPerCustomer)
            .Select(i => PushDevice.Register(UserId, "fcm", null, $"h-{i}", "c", Now.AddDays(-20 + i)))
            .ToList();
        _devices.ForUserAsync(UserId, Arg.Any<CancellationToken>()).Returns(owned);

        await DeviceHandler().Handle(new RegisterDeviceCommand(UserId, "fcm", "brand-new", null), CancellationToken.None);

        _devices.Received(1).Remove(owned[0]);
        _devices.Received(1).Add(Arg.Any<PushDevice>());
    }

    // ----- invite

    [Fact]
    public async Task Invite_uses_the_customers_own_code()
    {
        _invite.LinkFor("K7M2Q9XA").Returns("https://loghmechiapp.ir/i/K7M2Q9XA");
        _invite.TextFor("K7M2Q9XA").Returns("text K7M2Q9XA");

        var result = await new GetInviteQueryHandler(_profiles, _invite).Handle(new GetInviteQuery(UserId), CancellationToken.None);

        result.Value.ShouldBe(new InviteDto("K7M2Q9XA", "https://loghmechiapp.ir/i/K7M2Q9XA", "text K7M2Q9XA"));
    }

    // ----- anonymization

    [Fact]
    public async Task Anonymization_touches_only_profiles_past_the_retention_and_drops_their_devices()
    {
        var old = CustomerProfile.Create(Ids.New(), "AAAA2222", Now.AddDays(-90));
        old.Rename("Old");
        old.Delete(Now.AddDays(-31));
        var device = PushDevice.Register(old.Id, "fcm", null, "h", "c", Now.AddDays(-40));
        _profiles.DueForAnonymizationAsync(Now - CustomerProfile.RetentionAfterDeletion, 100, Arg.Any<CancellationToken>()).Returns([old]);
        _devices.ForUserAsync(old.Id, Arg.Any<CancellationToken>()).Returns([device]);

        var addresses = Substitute.For<IAddressRepository>();
        var result = await new AnonymizeDeletedAccountsCommandHandler(_profiles, _devices, addresses, _clock)
            .Handle(new AnonymizeDeletedAccountsCommand(), CancellationToken.None);

        result.Value.ShouldBe(1);
        old.Name.ShouldBeNull();
        _devices.Received(1).Remove(device);
        await addresses.Received(1).PurgeAsync(old.Id, Arg.Any<CancellationToken>());
    }
}

/// <summary>E3 T2: input rules and secrecy of the commands. Real code, green from the start.</summary>
public sealed class ProfileValidatorTests
{
    private static readonly Guid UserId = Ids.New();

    [Fact]
    public void Put_settings_needs_every_field()
    {
        var validator = new UpdateSettingsCommandValidator();

        validator.Validate(new UpdateSettingsCommand(UserId, true, null, false)).IsValid.ShouldBeFalse();
        validator.Validate(new UpdateSettingsCommand(UserId, true, true, false)).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("fcm", "t", null, true)]
    [InlineData("webpush", "t", "web", true)]
    [InlineData("sms", "t", null, false)]
    [InlineData("fcm", "", null, false)]
    [InlineData("fcm", "t", "windows", false)]
    public void Device_input_is_validated(string channel, string token, string? platform, bool valid)
        => new RegisterDeviceCommandValidator().Validate(new RegisterDeviceCommand(UserId, channel, token, platform)).IsValid.ShouldBe(valid);

    [Fact]
    public void The_device_command_never_prints_its_token()
        => new RegisterDeviceCommand(UserId, "fcm", "secret-push-token", null).ToString().ShouldNotContain("secret-push-token");

    // ----- validators

    [Theory]
    [InlineData("Sara", null, true)]
    [InlineData("", null, false)]
    [InlineData(null, "AB", false)]
    [InlineData(null, "ABCD-2345", false)]
    [InlineData(null, "abcd2345", true)]
    public void Patch_input_is_validated(string? name, string? code, bool valid)
        => new UpdateMeCommandValidator().Validate(new UpdateMeCommand(UserId, name, code, null)).IsValid.ShouldBe(valid);
}
