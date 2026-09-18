using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrderLab.Api.Endpoints.Orders;
using OrderLab.Catalog.Application.Products;
using OrderLab.Catalog.Contracts;
using OrderLab.Ordering.Application.Idempotency;
using OrderLab.Ordering.Application.Orders;
using OrderLab.Ordering.Application.PlaceOrder;
using OrderLab.Ordering.Domain.Orders;

namespace OrderLab.Api.IntegrationTests;

public sealed class PlaceOrderApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;

    public PlaceOrderApiTests(WebApplicationFactory<Program> factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Post_returns_bad_request_when_idempotency_key_is_missing()
    {
        using var client = CreateClient(new FakeProductSnapshotReader());

        var response = await client.PostAsJsonAsync("/orders", ValidRequest());
        var body = await response.Content.ReadFromJsonAsync<ApiErrorResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("IDEMPOTENCY_KEY_REQUIRED", body!.Code);
        Assert.False(string.IsNullOrWhiteSpace(body.CorrelationId));
    }

    [Fact]
    public async Task Post_returns_unauthorized_when_actor_identity_is_missing()
    {
        using var client = _factory.CreateClient();
        using var request = ValidRequest();
        request.Headers.Add("Idempotency-Key", $"key-{Guid.NewGuid():N}");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Post_returns_bad_request_when_quantity_is_not_positive()
    {
        using var client = CreateClient(new FakeProductSnapshotReader());
        using var request = new HttpRequestMessage(HttpMethod.Post, "/orders")
        {
            Content = JsonContent.Create(new { customerId = Guid.NewGuid(), paymentToken = "card-ok", items = new[] { new { sku = "SKU-1", quantity = 0 } } }),
        };
        request.Headers.Add("Idempotency-Key", "key-1");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_returns_accepted_with_order_id_for_a_valid_request()
    {
        using var client = CreateClient(new FakeProductSnapshotReader());
        using var request = ValidRequest();
        request.Headers.Add("Idempotency-Key", "key-1");

        var response = await client.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<PlaceOrderResponse>();

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.NotEqual(Guid.Empty, body!.OrderId);
    }

    [Fact]
    public async Task Post_returns_service_unavailable_when_catalog_is_temporarily_unavailable()
    {
        using var client = CreateClient(new UnavailableProductSnapshotReader());
        using var request = ValidRequest();
        request.Headers.Add("Idempotency-Key", "key-1");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Post_returns_conflict_when_requested_sku_is_not_sellable()
    {
        using var client = CreateClient(new EmptyProductSnapshotReader());
        using var request = ValidRequest();
        request.Headers.Add("Idempotency-Key", "key-1");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Health_live_reports_a_running_process_without_database_access()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Health_ready_reports_each_database_context()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health/ready");
        var body = await response.Content.ReadFromJsonAsync<HealthReadyResponse>();

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable });
        Assert.NotNull(body);
        Assert.NotNull(body!.Contexts);
        Assert.Contains("catalog", body.Contexts.Keys);
        Assert.Contains("ordering", body.Contexts.Keys);
        Assert.Contains("payment", body.Contexts.Keys);
        Assert.Contains("inventory", body.Contexts.Keys);
    }

    [Fact]
    public async Task Response_preserves_a_safe_supplied_correlation_id()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Correlation-ID", "request-12345");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("request-12345", response.Headers.GetValues("X-Correlation-ID").Single());
    }

    [Fact]
    public async Task Response_replaces_an_unsafe_correlation_id()
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Correlation-ID", new string('a', 256));

        var response = await client.SendAsync(request);
        var correlationId = response.Headers.GetValues("X-Correlation-ID").Single();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(new string('a', 256), correlationId);
        Assert.True(correlationId.Length <= 255);
    }

    [Fact]
    public async Task Diagnostics_rejects_customer_actor()
    {
        using var client = _factory.CreateClient();
        AddCustomerActor(client);

        var response = await client.GetAsync("/diagnostics/outbox/pending");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("operator")]
    [InlineData("admin")]
    public async Task Diagnostics_allows_operator_roles(string role)
    {
        using var client = _factory.CreateClient();
        AddActor(client, role);

        var response = await client.GetAsync("/diagnostics/outbox/pending");

        Assert.NotEqual(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Cancel_returns_accepted_while_the_order_is_cancellation_pending()
    {
        var order = Order.Place(Guid.NewGuid(), [
            new OrderItemDraft("SKU-1", "Keyboard", new OrderLab.BuildingBlocks.Domain.Money(50m, "USD"), 1),
        ]);
        var repository = new FakeOrderRepository(order);
        using var client = _factory
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<IOrderRepository>();
                services.AddSingleton<IOrderRepository>(repository);
            }))
            .CreateClient();
        AddCustomerActor(client);
        var response = await client.PostAsync($"/orders/{order.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal(OrderStatus.CancellationPending, order.Status);
    }

    [Fact]
    public async Task Cancel_returns_not_found_when_the_order_does_not_exist()
    {
        using var client = _factory
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                services.RemoveAll<IOrderRepository>();
                services.AddSingleton<IOrderRepository, FakeOrderRepository>();
            }))
            .CreateClient();
        AddCustomerActor(client);

        var response = await client.PostAsync($"/orders/{Guid.NewGuid()}/cancel", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private HttpClient CreateClient(IProductSnapshotReader snapshotReader)
    {
        var client = _factory
            .WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.RemoveAll<IProductSnapshotReader>();
            services.RemoveAll<IOrderRepository>();
            services.RemoveAll<IIdempotencyStore>();
            services.AddSingleton(snapshotReader);
            services.AddSingleton<IOrderRepository, FakeOrderRepository>();
            services.AddSingleton<IIdempotencyStore, FakeIdempotencyStore>();
        }))
            .CreateClient();
        AddCustomerActor(client);
        return client;
    }

    private static void AddCustomerActor(HttpClient client)
    {
        AddActor(client, "customer");
    }

    private static void AddActor(HttpClient client, string role)
    {
        client.DefaultRequestHeaders.Add("X-Actor-Id", "customer-1");
        client.DefaultRequestHeaders.Add("X-Actor-Role", role);
    }

    private static HttpRequestMessage ValidRequest() => new(HttpMethod.Post, "/orders")
    {
        Content = JsonContent.Create(new { customerId = Guid.NewGuid(), paymentToken = "card-ok", items = new[] { new { sku = "SKU-1", quantity = 1 } } }),
    };

    private sealed record ApiErrorResponse(string Code, int Status, string Title, string? Detail, string CorrelationId);

    private sealed record HealthReadyResponse(string Status, Dictionary<string, bool> Contexts);

    private sealed class FakeProductSnapshotReader : IProductSnapshotReader
    {
        public Task<IReadOnlyList<ProductSnapshot>> GetSellableProducts(
            IReadOnlyCollection<string> skus,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProductSnapshot>>([
                new ProductSnapshot(Guid.NewGuid(), "SKU-1", "Keyboard", 50m, "USD"),
            ]);
    }

    private sealed class UnavailableProductSnapshotReader : IProductSnapshotReader
    {
        public Task<IReadOnlyList<ProductSnapshot>> GetSellableProducts(
            IReadOnlyCollection<string> skus,
            CancellationToken cancellationToken) => throw new CatalogUnavailableException();
    }

    private sealed class EmptyProductSnapshotReader : IProductSnapshotReader
    {
        public Task<IReadOnlyList<ProductSnapshot>> GetSellableProducts(
            IReadOnlyCollection<string> skus,
            CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ProductSnapshot>>([]);
    }

    private sealed class FakeOrderRepository(Order? existingOrder = null) : IOrderRepository
    {
        private Order? _existingOrder = existingOrder;

        public Task Add(Order order, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<Order?> Get(Guid orderId, CancellationToken cancellationToken) =>
            Task.FromResult(orderId == _existingOrder?.Id ? _existingOrder : null);
    }

    private sealed class FakeIdempotencyStore : IIdempotencyStore
    {
        private readonly Dictionary<string, Guid> _orderIds = [];

        public Task<Guid?> GetOrderId(string key, CancellationToken cancellationToken) =>
            Task.FromResult(_orderIds.GetValueOrDefault(key) is var orderId && orderId != Guid.Empty ? orderId : (Guid?)null);

        public Task Store(string key, Guid orderId, CancellationToken cancellationToken)
        {
            _orderIds[key] = orderId;
            return Task.CompletedTask;
        }
    }
}