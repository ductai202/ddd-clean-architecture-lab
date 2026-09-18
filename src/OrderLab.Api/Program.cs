using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using OrderLab.Api.Authentication;
using OrderLab.Api.Authorization;
using OrderLab.Api.Diagnostics;
using OrderLab.Api.Middleware;
using OrderLab.Api.Endpoints.Orders;
using OrderLab.Api.Endpoints.Health;
using OrderLab.Api.Endpoints.Diagnostics;
using OrderLab.Api.Workers;
using OrderLab.Catalog.Application.Products;
using OrderLab.Catalog.Contracts;
using OrderLab.Catalog.Infrastructure.Persistence;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.Inventory.Infrastructure.Consumers;
using OrderLab.Inventory.Infrastructure.Persistence;
using OrderLab.Ordering.Application.Idempotency;
using OrderLab.Ordering.Application.CancelOrder;
using OrderLab.Ordering.Application.Auditing;
using OrderLab.Ordering.Application.Orders;
using OrderLab.Ordering.Application.PlaceOrder;
using OrderLab.Ordering.Domain.Orders;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Payment.Application.Providers;
using OrderLab.Payment.Infrastructure.Consumers;
using OrderLab.Payment.Infrastructure.Persistence;
using OrderLab.Payment.Infrastructure.Providers;
using OrderLab.Payment.Infrastructure.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services
    .AddAuthentication(LocalActorAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, LocalActorAuthenticationHandler>(
        LocalActorAuthenticationHandler.SchemeName, _ => { });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(OrderLabPolicies.AuthenticatedActor, policy => policy.RequireAuthenticatedUser());
    options.AddPolicy(OrderLabPolicies.Operator, policy => policy.RequireRole("operator", "admin"));
});
var connectionString = builder.Configuration.GetConnectionString("OrderLab")
    ?? throw new InvalidOperationException("ConnectionStrings:OrderLab is required.");
builder.Services.AddDbContext<CatalogDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddDbContext<OrderingDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddDbContext<PaymentDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddDbContext<InventoryDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddSingleton<WorkerHealthState>();
builder.Services.AddScoped<PlaceOrderHandler>();
builder.Services.AddScoped<CancelOrderHandler>();
builder.Services.AddScoped<IAuditWriter, OrderingAuditWriter>();
builder.Services.AddScoped<IntegrationEventRouter>();
builder.Services.AddScoped<OutboxDispatcher>();
builder.Services.AddScoped<PaymentOutboxDispatcher>();
builder.Services.AddScoped<InventoryOutboxDispatcher>();
builder.Services.AddScoped<PaymentVerificationProcessor>();
builder.Services.AddHostedService<OutboxBackgroundService>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IIdempotencyStore, PostgresIdempotencyStore>();
builder.Services.AddScoped<IIntegrationEventOutbox, OrderingIntegrationEventOutbox>();
builder.Services.AddScoped<IProductSnapshotReader, ProductSnapshotReader>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Ordering.Contracts.Events.OrderPlacedV1>, OrderPlacedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Ordering.Contracts.Events.OrderCancellationRequestedV1>, OrderCancellationRequestedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Payment.Contracts.Events.PaymentAuthorizedV1>, PaymentAuthorizedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Payment.Contracts.Events.PaymentCancellationSettledV1>, PaymentCancellationSettledConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Inventory.Contracts.Events.StockReservedV1>, StockReservedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Inventory.Contracts.Events.StockReservationRejectedV1>, StockReservationRejectedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Payment.Contracts.Events.PaymentVoidedV1>, PaymentVoidedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Payment.Contracts.Events.PaymentAuthorizedV1>, OrderLab.Ordering.Infrastructure.Consumers.PaymentAuthorizedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Payment.Contracts.Events.AllStockReservedV1>, OrderLab.Ordering.Infrastructure.Consumers.StockReservedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Inventory.Contracts.Events.StockReservationRejectedV1>, OrderLab.Ordering.Infrastructure.Consumers.StockReservationRejectedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Payment.Contracts.Events.PaymentCapturedV1>, OrderLab.Ordering.Infrastructure.Consumers.PaymentCapturedConsumer>();
builder.Services.AddScoped<IIntegrationEventHandler<OrderLab.Inventory.Contracts.Events.OrderReservationsReleasedV1>, OrderLab.Ordering.Infrastructure.Consumers.OrderReservationsReleasedConsumer>();
builder.Services.AddScoped<IPaymentProvider, DeterministicPaymentProvider>();

var app = builder.Build();

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseExceptionHandler(exceptionHandlerApp => exceptionHandlerApp.UseMiddleware<ApiExceptionHandler>());
app.UseAuthentication();
app.UseAuthorization();

app.MapPlaceOrderEndpoint();
app.MapCancelOrderEndpoint();
app.MapFulfillmentEndpoints();
app.MapHealthEndpoints();
app.MapDiagnosticEndpoints();

app.Run();

public partial class Program;
