using Microsoft.EntityFrameworkCore;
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
var connectionString = builder.Configuration.GetConnectionString("OrderLab")
    ?? throw new InvalidOperationException("ConnectionStrings:OrderLab is required.");
builder.Services.AddDbContext<CatalogDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddDbContext<OrderingDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddDbContext<PaymentDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddDbContext<InventoryDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddScoped<PlaceOrderHandler>();
builder.Services.AddScoped<CancelOrderHandler>();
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

app.UseExceptionHandler(exceptionHandlerApp => exceptionHandlerApp.Run(async context =>
{
    var exception = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>()?.Error;
    var (statusCode, title) = exception switch
    {
        CatalogUnavailableException => (StatusCodes.Status503ServiceUnavailable, "Catalog is temporarily unavailable."),
        ProductUnavailableException => (StatusCodes.Status409Conflict, "A requested product is unavailable."),
        KeyNotFoundException => (StatusCodes.Status404NotFound, "The requested order was not found."),
        _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred."),
    };

    context.Response.StatusCode = statusCode;
    await context.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
    {
        Status = statusCode,
        Title = title,
    });
}));

app.MapPlaceOrderEndpoint();
app.MapCancelOrderEndpoint();
app.MapHealthEndpoints();
app.MapDiagnosticEndpoints();

app.Run();

public partial class Program;
