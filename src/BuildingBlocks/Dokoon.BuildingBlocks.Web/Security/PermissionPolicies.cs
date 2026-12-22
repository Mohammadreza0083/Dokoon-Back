using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Dokoon.BuildingBlocks.Web.Security;

/// <summary>Gates an admin route on the active Identity admin and any declared permission.</summary>
public static class PermissionPolicies
{
    public const string ActiveAdmin = "perm:";
    public static string For(string permission) => ActiveAdmin + permission;

    public static void AddPermissionPolicies(this IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Singleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAuthorizationHandler, CheckAdminPermission>());
        services.TryAddSingleton<IAdminCityScope, DenyUnconfiguredCityScope>();
        services.TryAddSingleton<IAdminRiskConfirmation, DenyUnconfiguredRiskConfirmation>();
    }

    private sealed class DenyUnconfiguredCityScope : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct) => Task.FromResult<AdminCityScope?>(null);
    }

    private sealed class DenyUnconfiguredRiskConfirmation : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult<Result>(CommonErrors.Forbidden);
    }

    private sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
    {
        public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
        {
            if (!policyName.StartsWith(ActiveAdmin, StringComparison.Ordinal))
            {
                return base.GetPolicyAsync(policyName);
            }

            var permission = policyName.Length == ActiveAdmin.Length ? null : policyName[ActiveAdmin.Length..];
            return Task.FromResult<AuthorizationPolicy?>(new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
                .RequireClaim(AuthorizationPolicies.AudienceClaim, AuthorizationPolicies.Admin)
                .AddRequirements(new AdminPermissionRequirement(permission)).Build());
        }
    }

    private sealed record AdminPermissionRequirement(string? Permission) : IAuthorizationRequirement;

    private sealed class CheckAdminPermission(IPermissionChecker checker) : AuthorizationHandler<AdminPermissionRequirement>
    {
        protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminPermissionRequirement requirement)
        {
            var id = AccessClaims.UserIdOf(context.User);
            var ct = (context.Resource as Microsoft.AspNetCore.Http.HttpContext)?.RequestAborted ?? CancellationToken.None;
            if (id != Guid.Empty && await checker.HasAsync(id, requirement.Permission, ct))
            {
                context.Succeed(requirement);
            }
        }
    }
}
