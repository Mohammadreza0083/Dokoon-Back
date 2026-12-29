using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Dispatch.Contracts;
using Dokoon.Modules.Ordering.Application.Abstractions;
using Dokoon.Modules.Ordering.Application.Admin;
using Dokoon.Modules.Ordering.Application.Checkout;
using Dokoon.Modules.Ordering.Application.CustomerOrders;
using Dokoon.Modules.Ordering.Application.Realtime;
using Dokoon.Modules.Ordering.Application.RestaurantOrders;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Ordering.Infrastructure;
using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Dokoon.Modules.Ordering.Infrastructure.Realtime;
using Dokoon.Modules.Payments.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Ordering.Endpoints;

/// <summary>Composition entry point of the Ordering module.</summary>
public sealed class OrderingModule : IModule
{
    /// <inheritdoc />
    public string Name => "Ordering";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<OrderingDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            OrderingDbContext.SchemaName,
            typeof(OrderingDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<OrderingDbContext>(sp.GetRequiredService<OrderingDbContext>()));
        services.AddScoped<IRouteEstimator, RouteEstimator>();
        services.AddScoped<IPaymentAvailability, PaymentAvailability>();
        services.AddScoped<OrderHistoryReader>();
        services.AddScoped<IAdminCustomerOrders, AdminCustomerOrderReader>();
        services.AddScoped<IPromoOrderUsage, PromoOrderUsageReader>();
        services.AddScoped<IAdminOrderStore, AdminOrderStore>();
        services.AddScoped<IAdminOrderReportStore, AdminOrderReportStore>();
        services.AddScoped<IAdminOrderLimitStore, AdminOrderLimitStore>();
        services.AddScoped<IOrderStuckPolicy>(sp => sp.GetRequiredService<IAdminOrderLimitStore>());
        services.AddScoped<AdminOrderPauseStore>();
        services.AddScoped<IAdminOrderPauses>(sp => sp.GetRequiredService<AdminOrderPauseStore>());
        services.AddScoped<IOrderPausePolicy>(sp => sp.GetRequiredService<AdminOrderPauseStore>());
        services.AddScoped<AdminOrderPresentation>();
        services.AddScoped<ICustomerOrderHistory>(sp => sp.GetRequiredService<OrderHistoryReader>());
        services.AddScoped<ICustomerFoodHistory>(sp => sp.GetRequiredService<OrderHistoryReader>());
        services.AddScoped<IOrderNotificationInfo>(sp => sp.GetRequiredService<OrderHistoryReader>());
        services.AddOptions<AcceptDeadlineOptions>().BindConfiguration("Ordering").ValidateOnStart();
        services.AddSingleton<IValidateOptions<AcceptDeadlineOptions>, AcceptDeadlineOptionsValidator>();
        services.AddSingleton<AcceptDeadlinePolicy>();
        services.AddSingleton<IAcceptDeadlinePolicy>(sp => sp.GetRequiredService<AcceptDeadlinePolicy>());
        services.AddSingleton<IOrderPolicyInfo>(sp => sp.GetRequiredService<AcceptDeadlinePolicy>());
        services.AddScoped<IOrderCheckoutEvaluator, OrderCheckoutEvaluator>();
        services.AddScoped<ICheckoutQuoteStore, CheckoutQuoteStore>();
        services.AddScoped<IOrderPlacementWriter, OrderPlacementWriter>();
        services.AddScoped<ICustomerOrderStore, CustomerOrderStore>();
        services.AddScoped<INoCourierChoiceOrderStore, NoCourierChoiceOrderStore>();
        services.AddScoped<IIntegrationEventConsumer<NoCourierChoiceClaimed>, NoCourierChoiceConsumer>();
        services.AddScoped<IActiveOrders, ActiveOrders>();
        services.AddScoped<IRestaurantOrderVolumes, RestaurantOrderVolumes>();
        services.AddScoped<OrderPaymentViewReader>();
        services.AddScoped<IOrderPaymentView>(sp => sp.GetRequiredService<OrderPaymentViewReader>());
        services.AddScoped<IAdminCashPayments>(sp => sp.GetRequiredService<OrderPaymentViewReader>());
        services.AddScoped<PaymentDeadlineExpirer>();
        services.AddScoped<IIntegrationEventConsumer<PaymentSucceeded>, PaymentEventConsumers>();
        services.AddScoped<IIntegrationEventConsumer<PaymentFailed>, PaymentEventConsumers>();
        services.AddScoped<IIntegrationEventConsumer<PaymentRefunded>, PaymentEventConsumers>();
        services.AddScoped<IRestaurantOrderStore, RestaurantOrderStore>();
        services.AddScoped<ICourierRescueOrderStore, RestaurantOrderStore>();
        services.AddScoped<ICourierRescueQuoteStore, CourierRescueQuoteStore>();
        services.AddHostedService<AcceptDeadlineExpirer>();
        services.AddHostedService<PaymentDeadlineExpirer>();
        services.AddScoped<OrderDispatchInfoReader>();
        services.AddScoped<IOrderDispatchInfo>(sp => sp.GetRequiredService<OrderDispatchInfoReader>());
        services.AddScoped<IOrderDispatchCityLookup>(sp => sp.GetRequiredService<OrderDispatchInfoReader>());
        services.AddScoped<IIntegrationEventConsumer<CourierAssigned>, DispatchEventConsumers>();
        services.AddScoped<IIntegrationEventConsumer<CourierReleased>, DispatchEventConsumers>();
        services.AddScoped<IIntegrationEventConsumer<DeliveryStageChanged>, DispatchEventConsumers>();
        services.AddScoped<IIntegrationEventConsumer<DeliveryPickedUp>, DispatchEventConsumers>();
        services.AddScoped<IIntegrationEventConsumer<DeliveryCompleted>, DispatchEventConsumers>();
        services.AddScoped<IRestaurantFinanceOrders, RestaurantFinanceOrders>();
        services.AddScoped<ICommissionOrderReads, CommissionOrderReads>();
        services.AddScoped<IDashboardOrderReads, DashboardOrderReads>();
        services.AddOutboxDispatcher<OrderingDbContext>();
        services.AddOrderingRealtime();
        services.AddOptions<OrderStreamOptions>().BindConfiguration("Ordering")
            .Validate(options => options.StreamTicketTtlSeconds is
                    >= OrderStreamOptions.MinTicketTtlSeconds and <= OrderStreamOptions.MaxTicketTtlSeconds,
                "Ordering:StreamTicketTtlSeconds must be between 1 and 120.")
            .ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<OrderStreamOptions>>().Value);
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        CheckoutEndpoints.Map(v1);
        OrderEndpoints.Map(v1);
        CustomerOrderEndpoints.Map(v1);
        AdminOrderEndpoints.Map(v1);
        AdminOrderPauseEndpoints.Map(v1);
        RestaurantOrderEndpoints.Map(v1);
        OrderStreamEndpoints.Map(v1);
    }
}
