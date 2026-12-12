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
}
