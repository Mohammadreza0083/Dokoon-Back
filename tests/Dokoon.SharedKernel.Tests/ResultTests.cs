namespace Dokoon.SharedKernel.Tests;

public sealed class ResultTests
{
    private static readonly Error SomeError = new("SOME_CODE", "message", ErrorKind.Conflict);

    [Fact]
    public void Success_carries_value()
    {
        Result<int> r = 5;
        r.IsSuccess.ShouldBeTrue();
        r.IsFailure.ShouldBeFalse();
        r.Value.ShouldBe(5);
        Should.Throw<InvalidOperationException>(() => r.Error);
    }

    [Fact]
    public void Failure_carries_error_and_hides_value()
    {
        Result<int> r = SomeError;
        r.IsFailure.ShouldBeTrue();
        r.Error.ShouldBe(SomeError);
        Should.Throw<InvalidOperationException>(() => r.Value);
    }

    [Fact]
    public void Non_generic_result_works()
    {
        Result.Success().IsSuccess.ShouldBeTrue();
        Result.Failure(SomeError).Error.Code.ShouldBe("SOME_CODE");
    }

    [Fact]
    public void Failure_can_be_created_generically_through_static_abstract_factory()
    {
        static T Fail<T>(Error e) where T : IFailureFactory<T> => T.Failure(e);

        Fail<Result<string>>(SomeError).Error.ShouldBe(SomeError);
        Fail<Result>(SomeError).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Validation_error_carries_fields_in_details()
    {
        var fields = new Dictionary<string, string[]> { ["phone"] = ["required"] };
        var e = CommonErrors.Validation(fields);

        e.Code.ShouldBe("VALIDATION_FAILED");
        e.Kind.ShouldBe(ErrorKind.Validation);
        e.Message.ShouldBe("The submitted data is invalid.");
        e.Details!["fields"].ShouldBe(fields);
    }

    [Theory]
    [InlineData("NOT_FOUND", ErrorKind.NotFound, "The requested item was not found.")]
    [InlineData("UNAUTHORIZED", ErrorKind.Unauthorized, "Sign in to continue.")]
    [InlineData("FORBIDDEN", ErrorKind.Forbidden, "You are not allowed to do this.")]
    [InlineData("CONFLICT", ErrorKind.Conflict, "The request conflicts with the current state.")]
    [InlineData("RATE_LIMITED", ErrorKind.RateLimited, "Too many requests. Try again shortly.")]
    [InlineData("SERVER_ERROR", ErrorKind.Unexpected, "Something went wrong. Please try again.")]
    [InlineData("BAD_REQUEST", ErrorKind.Validation, "The request is invalid.")]
    public void Common_errors_have_contract_codes_and_persian_messages(string code, ErrorKind kind, string message)
    {
        Error[] all = [CommonErrors.NotFound, CommonErrors.Unauthorized, CommonErrors.Forbidden, CommonErrors.Conflict,
                       CommonErrors.RateLimited, CommonErrors.Server, CommonErrors.BadRequest];
        var e = all.Single(x => x.Code == code);
        e.Kind.ShouldBe(kind);
        e.Message.ShouldBe(message);
    }
}
