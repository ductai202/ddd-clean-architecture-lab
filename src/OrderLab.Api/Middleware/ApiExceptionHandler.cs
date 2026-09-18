using Microsoft.AspNetCore.Diagnostics;
using OrderLab.BuildingBlocks.Api;
using OrderLab.Ordering.Application.PlaceOrder;

namespace OrderLab.Api.Middleware;

public sealed class ApiExceptionHandler
{
    private readonly ILogger<ApiExceptionHandler> _logger;

    public ApiExceptionHandler(RequestDelegate next, ILogger<ApiExceptionHandler> logger)
    {
        _ = next;
        _logger = logger;
    }

    public async Task Invoke(HttpContext context)
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        var (statusCode, code, title) = exception switch
        {
            CatalogUnavailableException => (StatusCodes.Status503ServiceUnavailable, "CATALOG_UNAVAILABLE", "Catalog is temporarily unavailable."),
            ProductUnavailableException => (StatusCodes.Status409Conflict, "PRODUCT_UNAVAILABLE", "A requested product is unavailable."),
            KeyNotFoundException => (StatusCodes.Status404NotFound, "ORDER_NOT_FOUND", "The requested order was not found."),
            _ => (StatusCodes.Status500InternalServerError, "INTERNAL_ERROR", "An unexpected error occurred."),
        };

        if (exception is not null)
        {
            _logger.LogError(exception, "Unhandled API exception. Code={Code}", code);
        }

        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(new ApiErrorResponse(
            code,
            statusCode,
            title,
            CorrelationIdMiddleware.Get(context)));
    }
}