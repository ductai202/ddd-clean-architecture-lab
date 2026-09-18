using OrderLab.BuildingBlocks.Api;

namespace OrderLab.Api.Middleware;

public sealed class CorrelationIdMiddleware(RequestDelegate next)
{
    public async Task Invoke(HttpContext context, ILogger<CorrelationIdMiddleware> logger)
    {
        var supplied = context.Request.Headers.TryGetValue("X-Correlation-ID", out var header)
            ? header.ToString()
            : null;
        var correlationId = CorrelationId.From(supplied).Value;

        context.Items[typeof(CorrelationIdMiddleware)] = correlationId;
        context.Response.Headers["X-Correlation-ID"] = correlationId;

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId }))
        {
            await next(context);
        }
    }

    public static string Get(HttpContext context) =>
        context.Items.TryGetValue(typeof(CorrelationIdMiddleware), out var value) && value is string correlationId
            ? correlationId
            : CorrelationId.Generate().Value;
}