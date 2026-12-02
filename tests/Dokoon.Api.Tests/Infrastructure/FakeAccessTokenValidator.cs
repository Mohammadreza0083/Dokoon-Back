using System.Collections.Concurrent;
using Dokoon.BuildingBlocks.Application.Security;

namespace Dokoon.Api.Tests.Infrastructure;

/// <summary>Stands in for the Identity module's validator, so HTTP tests need neither Postgres nor Redis.</summary>
public sealed class FakeAccessTokenValidator : IAccessTokenValidator
{
    private readonly ConcurrentDictionary<string, AccessPrincipal> _tokens = new();

    public void Accept(string token, AccessPrincipal principal) => _tokens[token] = principal;

    public void Revoke(string token) => _tokens.TryRemove(token, out _);

    public Task<AccessPrincipal?> ValidateAsync(string token, CancellationToken ct)
        => Task.FromResult(_tokens.TryGetValue(token, out var principal) ? principal : null);
}
