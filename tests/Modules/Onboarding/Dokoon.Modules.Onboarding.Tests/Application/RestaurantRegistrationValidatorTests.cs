using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Onboarding.Application.Registration;
using FluentValidation;

namespace Dokoon.Modules.Onboarding.Tests.Application;

public sealed class RestaurantRegistrationValidatorTests
{
    private static SubmitRestaurantRegistrationCommand Command(IReadOnlyList<RegistrationDocumentInput> docs)
        => new(Ids.New(), new RestaurantRegistrationInput(
            "Test Restaurant", "Test address 12", 35.7, 51.4, "IR890000000000000012344567", true, docs));

    [Fact]
    public void A_document_type_may_appear_only_once()
    {
        var docType = Ids.New();

        var result = new SubmitRestaurantRegistrationValidator().Validate(
            Command([new(docType, Ids.New()), new(docType, Ids.New())]));

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(error => error.PropertyName == "Input.Docs");
    }

    [Fact]
    public void Distinct_document_types_pass()
    {
        var result = new SubmitRestaurantRegistrationValidator().Validate(
            Command([new(Ids.New(), Ids.New()), new(Ids.New(), Ids.New())]));

        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("RESTAURANT", null, 3.0)]
    [InlineData("RESTAURANT", 10000L, null)]
    [InlineData("RESTAURANT", -1L, 3.0)]
    [InlineData("RESTAURANT", 10000L, 0.0)]
    [InlineData("UNKNOWN", null, null)]
    public void Explicit_invalid_delivery_settings_are_rejected(string provider, long? fee, double? radius)
    {
        var valid = Command([]).Input;
        var body = System.Text.Json.JsonSerializer.Serialize(new
        {
            valid.Name,
            valid.Address,
            valid.Lat,
            valid.Lng,
            valid.Sheba,
            DeliveryProvider = provider,
            OwnCourierFee = fee,
            OwnCourierRadiusKm = radius,
        });
        var input = System.Text.Json.JsonSerializer.Deserialize<RestaurantRegistrationInput>(body)!;
        var result = new SubmitRestaurantRegistrationValidator().Validate(new SubmitRestaurantRegistrationCommand(Ids.New(), input));
        result.IsValid.ShouldBeFalse();
    }

    [Theory]
    [InlineData(20_001L, 5.0, "ownCourierFee")]
    [InlineData(20_000L, 5.1, "ownCourierRadiusKm")]
    public async Task Registration_rejects_values_above_configured_limits(long fee, double radius, string field)
    {
        var finance = Substitute.For<IGlobalFinancePolicy>();
        finance.ReadAsync(Arg.Any<CancellationToken>()).Returns(new GlobalFinancePolicy(12, null, 80, new OwnCourierLimits(20_000, 5), []));
        var handler = new RestaurantRegistrationHandler(null!, null!, null!, null!, null!, null!, null!, null!, TimeProvider.System, finance);
        var command = Command([]);
        command = command with { Input = command.Input with { DeliveryProvider = "RESTAURANT", OwnCourierFee = fee, OwnCourierRadiusKm = radius } };
        var result = await handler.Handle(command, CancellationToken.None);
        result.IsFailure.ShouldBeTrue();
        result.Error.Kind.ShouldBe(ErrorKind.Validation);
        var fields = (IReadOnlyDictionary<string, string[]>)result.Error.Details!["fields"]!;
        fields.Keys.ShouldContain(field);
    }
}
