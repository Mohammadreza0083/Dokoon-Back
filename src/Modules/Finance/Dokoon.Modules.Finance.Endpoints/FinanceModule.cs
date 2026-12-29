using System.Security.Claims;
using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.BuildingBlocks.Web.Errors;
using Dokoon.BuildingBlocks.Web.Idempotency;
using Dokoon.BuildingBlocks.Web.Paging;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Contracts;
using Dokoon.Modules.Finance.Infrastructure;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Contracts;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Finance.Endpoints;

/// <summary>Composition and restaurant-facing endpoints for Finance.</summary>
public sealed class FinanceModule : IModule
{
    /// <inheritdoc />
    public string Name => "Finance";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<FinanceDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            FinanceDbContext.Schema, typeof(FinanceDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<FinanceDbContext>(sp.GetRequiredService<FinanceDbContext>()));
        services.AddScoped<IFrozenStatementStore, FrozenStatementStore>();
        services.AddOptions<FinanceDefaults>().BindConfiguration("Finance")
            .Validate(options => options.DefaultCommissionRate is >= 0 and <= 100, "Finance:DefaultCommissionRate must be between 0 and 100.")
            .Validate(options => options.Debt.DefaultCap is null or >= 0, "The restaurant debt cap must be nonnegative.")
            .Validate(options => options.Debt.WarnPercent is >= 1 and <= 100, "Finance:Debt:WarnPercent must be between 1 and 100.")
            .Validate(options => options.PayoutApprovalThreshold > 0, "Finance:PayoutApprovalThreshold must be positive.")
            .ValidateOnStart();
        services.AddSingleton(sp => new PayoutApprovalPolicy(sp.GetRequiredService<IOptions<FinanceDefaults>>().Value.PayoutApprovalThreshold));
        services.AddScoped<FinanceSettingsStore>();
        services.AddScoped<IFinanceSettingsStore>(sp => sp.GetRequiredService<FinanceSettingsStore>());
        services.AddScoped<IGlobalFinancePolicy>(sp => sp.GetRequiredService<FinanceSettingsStore>());
        services.AddScoped<IFaultCostPolicy>(sp => sp.GetRequiredService<FinanceSettingsStore>());
        services.AddScoped<RestaurantDebtReader>();
        services.AddScoped<GetRestaurantDebtHandler>();
        services.AddScoped<IIntegrationEventConsumer<RestaurantDebtPaid>, RestaurantDebtPaymentConsumer>();
        services.AddScoped<IRestaurantCashDebtGate, RestaurantCashDebtGate>();
        services.AddScoped<RestaurantSettlementReader>();
        services.AddSingleton<IRestaurantInvoiceWriter, RestaurantInvoicePdf>();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        AdminStatementEndpoints.Map(v1);
        AdminFinanceExportEndpoints.Map(v1);
        AdminFinanceSettingsEndpoints.Map(v1);
        v1.MapGet("/admin/dashboard", async (Guid? cityId, ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetAdminDashboardQuery(AccessClaims.UserIdOf(user), cityId), ct))
                .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.ActiveAdmin)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("dashboard")
            .Produces<DashboardDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        v1.MapGet("/admin/reports/commission", async (Guid? cityId, Guid? restaurantId, DateOnly? from, DateOnly? to,
                ClaimsPrincipal user, ISender sender, CancellationToken ct)
            => (await sender.Send(new GetCommissionReportQuery(AccessClaims.UserIdOf(user), cityId, restaurantId, from, to), ct))
                .ToHttpResult(TypedResults.Ok))
            .RequireAuthorization(AuthorizationPolicies.Admin, PermissionPolicies.For(FinanceAdminPolicy.Manage))
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("admin-finance")
            .Produces<CommissionReportDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        var restaurant = v1.MapGroup("/r")
            .RequireAuthorization(AuthorizationPolicies.Restaurant)
            .RequireRateLimiting(RateLimitPolicies.General)
            .WithTags("reports")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests);

        restaurant.MapGet("/reports", async (string? period, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantReportQuery(AccessClaims.UserIdOf(user), period), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("Report on the restaurant's delivered orders")
            .Produces<RestaurantReportDto>()
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        restaurant.MapGet("/debt", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantDebtQuery(AccessClaims.UserIdOf(user)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("Read the restaurant's debt, its cap and whether cash is disabled")
            .Produces<DebtBalanceDto>();

        restaurant.MapPost("/debt/payment", async (DebtPaymentRequest request, ClaimsPrincipal user, HttpContext context,
                ISender sender, CancellationToken ct)
                => (await sender.Send(new StartRestaurantDebtPaymentCommand(AccessClaims.UserIdOf(user), request.Amount,
                    SessionCookie.AuthenticatedWithCookie(context)), ct)).ToHttpResult(TypedResults.Ok))
            .RequireRateLimiting(RateLimitPolicies.Checkout)
            .RequireIdempotencyKey()
            .WithSummary("Start an online payment of restaurant debt")
            .Produces<DebtPaymentInit>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        restaurant.MapGet("/settlements", async (ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new ListRestaurantSettlementsQuery(AccessClaims.UserIdOf(user)), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("List the restaurant's settlements")
            .Produces<RestaurantSettlementDto[]>()
            .ExemptFromPaging("Each restaurant receives at most 25 finalized statements and its single live preview.");

        restaurant.MapGet("/settlements/{id}", async (string id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantSettlementQuery(AccessClaims.UserIdOf(user), id), ct))
                    .ToHttpResult(TypedResults.Ok))
            .WithSummary("Read a restaurant settlement")
            .Produces<RestaurantSettlementDto>()
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

        restaurant.MapGet("/settlements/{id}/invoice", async (string id, ClaimsPrincipal user, ISender sender, CancellationToken ct)
                => (await sender.Send(new GetRestaurantInvoiceQuery(AccessClaims.UserIdOf(user), id), ct))
                    .ToHttpResult(invoice => TypedResults.File(invoice.Bytes, "application/pdf", invoice.FileName)))
            .WithSummary("Download the restaurant settlement PDF")
            .Produces(StatusCodes.Status200OK, contentType: "application/pdf")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity);
    }
}
