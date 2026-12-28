using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Support.Application;
using Dokoon.SharedKernel;
using NSubstitute;

namespace Dokoon.Modules.Support.Tests;

public sealed class SupportSettingsTests
{
    [Theory]
    [InlineData(true, "0315550199", "0315550199")]
    [InlineData(true, null, "0215550100")]
    [InlineData(false, "0315550199", "0215550100")]
    public async Task Admin_reads_resolve_phone_only_for_their_assigned_city(bool assigned, string? cityPhone, string expected)
    {
        var actor = Ids.New();
        var city = Ids.New();
        var ct = TestContext.Current.CancellationToken;
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(assigned ? city : null));
        var store = Substitute.For<ISupportSettings>();
        var global = SupportOptions.Defaults() with { Phone = "0215550100" };
        store.ReadAsync(ct).Returns(global);
        var phones = Substitute.For<ICitySupportPhoneReader>();
        phones.GetSupportPhoneAsync(city, ct).Returns(cityPhone);

        var reply = await new AdminSettingsHandler(scopes, store, phones).Handle(new AdminSettingsQuery(actor), ct);

        reply.Value.Phone.ShouldBe(expected);
        await phones.Received(assigned ? 1 : 0).GetSupportPhoneAsync(city, ct);
        global.Phone.ShouldBe("0215550100");
    }

    [Theory]
    [InlineData(" irregular ", false)]
    [InlineData(" clear note ", true)]
    public void Settings_require_at_least_ten_reason_characters_after_trimming(string reason, bool valid)
    {
        var request = new SaveSettingsCommand(Ids.New(), SupportOptions.Defaults(), reason, "fixture");

        new SaveSettingsValidator().Validate(request).IsValid.ShouldBe(valid);
    }

    [Fact]
    public async Task City_assignment_cannot_write_global_support_settings()
    {
        var actor = Ids.New();
        var scope = Substitute.For<IAdminCityScope>();
        var ct = TestContext.Current.CancellationToken;
        scope.GetAsync(actor, ct).Returns(new AdminCityScope(Ids.New()));
        var repository = Substitute.For<ISupportSettings>();
        var handler = new SaveSettingsHandler(scope, Substitute.For<IAdminRiskConfirmation>(), repository);
        var result = await handler.Handle(new(actor, SupportOptions.Defaults(), "Update", "test"), ct);
        result.Error.ShouldBe(CommonErrors.Forbidden);
        repository.ReceivedCalls().ShouldBeEmpty();
    }
}
