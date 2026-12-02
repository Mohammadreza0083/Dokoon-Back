namespace Dokoon.BuildingBlocks.Application;

/// <summary>
/// The command lost a race at commit: another request changed the same rows first (a concurrency
/// token or a unique key). Nothing was saved. The host answers 409 CONFLICT; the client may retry.
/// </summary>
public sealed class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException() : base("Another request changed the same data first.") { }

    public ConcurrencyConflictException(string message) : base(message) { }

    public ConcurrencyConflictException(string message, Exception inner) : base(message, inner) { }
}
