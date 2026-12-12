namespace Dokoon.Modules.Dispatch.Application.Abstractions;

/// <summary>The signed-in courier, taken from the session by the transport.</summary>
public interface ICurrentUser
{
    Guid UserId { get; }
}
