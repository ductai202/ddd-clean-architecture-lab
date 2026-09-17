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

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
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

        var response = await client.PostAsync($"/orders/{Guid.NewGuid()}/cancel", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private HttpClient CreateClient(IProductSnapshotReader snapshotReader) => _factory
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

    private static HttpRequestMessage ValidRequest() => new(HttpMethod.Post, "/orders")
    {
        Content = JsonContent.Create(new { customerId = Guid.NewGuid(), paymentToken = "card-ok", items = new[] { new { sku = "SKU-1", quantity = 1 } } }),
    };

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