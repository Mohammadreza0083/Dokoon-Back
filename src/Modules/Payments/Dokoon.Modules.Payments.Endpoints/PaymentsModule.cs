using Dokoon.BuildingBlocks.Application;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.BuildingBlocks.Web;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Application.Abstractions;
using Dokoon.Modules.Payments.Application.Gateways;
using Dokoon.Modules.Payments.Application.Payments;
using Dokoon.Modules.Payments.Application.Refunds;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.Modules.Payments.Infrastructure;
using Dokoon.Modules.Payments.Infrastructure.Gateways;
using Dokoon.Modules.Payments.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Payments.Endpoints;

/// <summary>Composition entry point of the Payments module.</summary>
public sealed class PaymentsModule : IModule
{
    private static readonly TimeSpan GatewayTimeout = TimeSpan.FromSeconds(10);

    private static SocketsHttpHandler CreateGatewayHandler() => new() { AllowAutoRedirect = false, UseCookies = false };

    /// <inheritdoc />
    public string Name => "Payments";

    /// <inheritdoc />
    public void AddServices(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddDbContext<PaymentsDbContext>((_, builder) => builder.UseDokoonPostgres(
            configuration["Database:ConnectionString"] ?? throw new InvalidOperationException("Database:ConnectionString is required."),
            PaymentsDbContext.SchemaName,
            typeof(PaymentsDbContext).Assembly));
        services.AddKeyedScoped<IUnitOfWork>(Name, (sp, _) => new EfUnitOfWork<PaymentsDbContext>(sp.GetRequiredService<PaymentsDbContext>()));
        services.AddOutboxDispatcher<PaymentsDbContext>();
        services.AddOptions<PaymentsOptions>().BindConfiguration("Payments").ValidateOnStart();
        services.AddSingleton<IValidateOptions<PaymentsOptions>, PaymentsOptionsValidator>();
        services.AddScoped<PaymentInitiator>();
        services.AddScoped<IPaymentInitiator>(sp => sp.GetRequiredService<PaymentInitiator>());
        services.AddScoped<IDebtPaymentInitiator>(sp => sp.GetRequiredService<PaymentInitiator>());
        services.AddScoped<IPaymentMethods, PaymentMethods>();
        services.AddScoped<IPaymentSettings, PaymentSettings>();
        services.AddScoped<ISettlePayment, SettlePaymentService>();
        services.AddScoped<IPaymentAlerts, PaymentAlerts>();
        services.AddScoped<IPaymentGatewayRegistry, PaymentGatewayRegistry>();
        services.AddScoped<IGatewaySettingsStore, GatewaySettingsStore>();
        services.AddScoped<IBrowserGatewayStore, BrowserGatewayStore>();
        services.AddScoped<IBrowserGatewayActionStore, BrowserGatewayActionStore>();
        services.AddScoped<Dokoon.BuildingBlocks.Infrastructure.Inbox.InboxGuard<PaymentsDbContext>>();
        services.AddScoped<IIntegrationEventConsumer<AdminGatewayActionRecorded>, AdminGatewayActionAudit>();
        services.AddScoped<PaymentStore>();
        services.AddScoped<IPaymentStore>(sp => sp.GetRequiredService<PaymentStore>());
        services.AddScoped<IPaymentSettlementStore>(sp => sp.GetRequiredService<PaymentStore>());
        services.AddScoped<IAdminPaymentReads, AdminPaymentReads>();
        services.AddAdminPaymentActions();
        services.AddScoped<IPaymentGateway, ZibalGateway>();
        services.AddScoped<IPaymentGateway, ZarinpalGateway>();
        services.AddHttpClient("payments-zibal", (sp, client) =>
        {
            client.BaseAddress = sp.GetRequiredService<IOptions<PaymentsOptions>>().Value.Gateways.Zibal.BaseUrl;
            client.Timeout = GatewayTimeout;
            client.MaxResponseContentBufferSize = 64 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(CreateGatewayHandler).RemoveAllLoggers();
        services.AddHttpClient("payments-zarinpal", (sp, client) =>
        {
            client.BaseAddress = sp.GetRequiredService<IOptions<PaymentsOptions>>().Value.Gateways.Zarinpal.BaseUrl;
            client.Timeout = GatewayTimeout;
            client.MaxResponseContentBufferSize = 64 * 1024;
        }).ConfigurePrimaryHttpMessageHandler(CreateGatewayHandler).RemoveAllLoggers();
        services.AddScoped<RefundStore>();
        services.AddScoped<IRefundCoverage>(sp => sp.GetRequiredService<RefundStore>());
        services.AddScoped<IIntegrationEventConsumer<OrderPickupRefundRequested>, RefundTriggers>();
        services.AddScoped<IAdminRefundStore>(sp => sp.GetRequiredService<RefundStore>());
        services.AddScoped<IReconciliationStore, ReconciliationStore>();
        services.AddScoped<IIntegrationEventConsumer<OrderCanceled>, RefundTriggers>();
        services.AddScoped<IIntegrationEventConsumer<OrderExpired>, RefundTriggers>();
        services.AddScoped<IIntegrationEventConsumer<OrderStatusChanged>, RefundTriggers>();
        services.AddScoped<IIntegrationEventConsumer<OrderPaymentOrphaned>, RefundTriggers>();
        services.AddHostedService<PaymentAttemptExpirer>();
        services.AddHostedService<RefundProcessor>();
        services.AddPaymentReconciliation();
    }

    /// <inheritdoc />
    public void MapEndpoints(IEndpointRouteBuilder v1)
    {
        BrowserGatewayEndpoints.Map(v1);
        PaymentCallbackEndpoints.Map(v1);
        AdminRefundEndpoints.Map(v1);
        AdminPaymentReadEndpoints.Map(v1);
        AdminPaymentActionEndpoints.Map(v1);
    }
}
