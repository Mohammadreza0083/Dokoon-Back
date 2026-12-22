namespace Dokoon.SharedKernel;

public enum ErrorKind { Validation, NotFound, Conflict, Unauthorized, Forbidden, RateLimited, Unexpected, ServiceUnavailable }

/// <summary>A business failure. <paramref name="Message"/> is user-facing text.</summary>
public sealed record Error(string Code, string Message, ErrorKind Kind)
{
    public IReadOnlyDictionary<string, object?>? Details { get; init; }
    public int? RetryAfterSec { get; init; }
}

public static class CommonErrors
{
    public static readonly Error BadRequest = new("BAD_REQUEST", "The request is invalid.", ErrorKind.Validation);
    public static readonly Error Unauthorized = new("UNAUTHORIZED", "Sign in to continue.", ErrorKind.Unauthorized);
    public static readonly Error Forbidden = new("FORBIDDEN", "You are not allowed to do this.", ErrorKind.Forbidden);
    public static readonly Error NotFound = new("NOT_FOUND", "The requested item was not found.", ErrorKind.NotFound);
    public static readonly Error Conflict = new("CONFLICT", "The request conflicts with the current state.", ErrorKind.Conflict);
    public static readonly Error RateLimited = new("RATE_LIMITED", "Too many requests. Try again shortly.", ErrorKind.RateLimited);
    public static readonly Error Server = new("SERVER_ERROR", "Something went wrong. Please try again.", ErrorKind.Unexpected);

    public static Error Validation(IReadOnlyDictionary<string, string[]> fields)
        => new("VALIDATION_FAILED", "The submitted data is invalid.", ErrorKind.Validation)
        {
            Details = new Dictionary<string, object?> { ["fields"] = fields },
        };
}
