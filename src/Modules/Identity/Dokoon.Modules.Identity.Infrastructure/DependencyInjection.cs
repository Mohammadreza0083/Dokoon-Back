using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dokoon.Modules.Identity.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// B-11: IdentityDbContext (+ factory for the attempt gate), keyed IUnitOfWork "Identity", repository,
    /// gate, hasher, code generator chosen by environment, SMS sender, IdentityOptions with ValidateOnStart.
    /// </summary>
    public static IServiceCollection AddIdentityInfrastructure(
        this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
        => throw new NotImplementedException("B-11");
}
