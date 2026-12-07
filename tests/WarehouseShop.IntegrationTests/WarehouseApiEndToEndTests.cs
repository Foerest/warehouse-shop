using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using WarehouseShop.Api.Endpoints;
using WarehouseShop.Application.Common;
using WarehouseShop.Application.Warehouses;
using WarehouseShop.Domain.Events;

namespace WarehouseShop.IntegrationTests;

public sealed class WarehouseApiEndToEndTests
{
    [Fact]
    public async Task GetWarehouses_paginates_across_multiple_pages_using_continuation_token()
    {
        await using var factory = new WarehouseApiFactory();
        using HttpClient client = factory.CreateClient();

        ContinuationPage<WarehouseSummaryDto>? page1 = await client
            .GetFromJsonAsync<ContinuationPage<WarehouseSummaryDto>>("/api/v1/warehouses?pageSize=2", TestContext.Current.CancellationToken);
        Assert.NotNull(page1);
        Assert.Equal(2, page1.Items.Count);
        Assert.True(page1.HasMore);
        Assert.NotNull(page1.ContinuationToken);

        string url2 = $"/api/v1/warehouses?pageSize=2&continuationToken={Uri.EscapeDataString(page1.ContinuationToken)}";
        ContinuationPage<WarehouseSummaryDto>? page2 = await client
            .GetFromJsonAsync<ContinuationPage<WarehouseSummaryDto>>(url2, TestContext.Current.CancellationToken);
        Assert.NotNull(page2);
        Assert.Equal(2, page2.Items.Count);
        Assert.True(page2.HasMore);
        Assert.NotNull(page2.ContinuationToken);

        string url3 = $"/api/v1/warehouses?pageSize=2&continuationToken={Uri.EscapeDataString(page2.ContinuationToken)}";
        ContinuationPage<WarehouseSummaryDto>? page3 = await client
            .GetFromJsonAsync<ContinuationPage<WarehouseSummaryDto>>(url3, TestContext.Current.CancellationToken);
        Assert.NotNull(page3);
        Assert.Single(page3.Items);
        Assert.False(page3.HasMore);
        Assert.Null(page3.ContinuationToken);
    }

    [Fact]
    public async Task GetWarehouseById_returns_warehouse_and_sets_ETag_header()
    {
        await using var factory = new WarehouseApiFactory();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage response = await client.GetAsync(
            "/api/v1/warehouses/wh-krk-01?warehouseName=Krakow-North",
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.Headers.ETag);

        WarehouseDetailDto? detail = await response.Content.ReadFromJsonAsync<WarehouseDetailDto>(TestContext.Current.CancellationToken);
        Assert.NotNull(detail);
        Assert.Equal("wh-krk-01", detail.Id);
        Assert.Equal(response.Headers.ETag.Tag, detail.ETag);
    }

    [Fact]
    public async Task BuyVehicles_succeeds_with_matching_IfMatch_ETag_and_dispatches_domain_event()
    {
        await using var factory = new WarehouseApiFactory();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage getResp = await client.GetAsync(
            "/api/v1/warehouses/wh-krk-01?warehouseName=Krakow-North",
            TestContext.Current.CancellationToken);
        string eTag = getResp.Headers.ETag!.Tag;

        using var postRequest = new HttpRequestMessage(HttpMethod.Post, "/api/v1/warehouses/wh-krk-01/purchases");
        postRequest.Headers.TryAddWithoutValidation("If-Match", eTag);
        postRequest.Content = JsonContent.Create(new BuyWarehouseVehiclesRequest("Krakow-North", [101]));

        using HttpResponseMessage postResp = await client.SendAsync(postRequest, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, postResp.StatusCode);

        PurchaseReceiptDto? receipt = await postResp.Content.ReadFromJsonAsync<PurchaseReceiptDto>(TestContext.Current.CancellationToken);
        Assert.NotNull(receipt);
        Assert.NotEqual(eTag, receipt.NewETag);
        Assert.Equal(29500m, receipt.TotalPrice);
        Assert.Single(factory.EventSpy.Events);
        Assert.Equal(101, factory.EventSpy.Events[0].VehicleId);
    }

    [Fact]
    public async Task BuyVehicles_with_stale_IfMatch_ETag_returns_409_Conflict_ProblemDetails()
    {
        await using var factory = new WarehouseApiFactory();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage getResp = await client.GetAsync(
            "/api/v1/warehouses/wh-krk-01?warehouseName=Krakow-North",
            TestContext.Current.CancellationToken);
        string initialETag = getResp.Headers.ETag!.Tag;

        // First purchase advances the ETag.
        using var firstReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/warehouses/wh-krk-01/purchases");
        firstReq.Headers.TryAddWithoutValidation("If-Match", initialETag);
        firstReq.Content = JsonContent.Create(new BuyWarehouseVehiclesRequest("Krakow-North", [101]));
        using HttpResponseMessage firstResp = await client.SendAsync(firstReq, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, firstResp.StatusCode);

        // Concurrent caller uses the stale ETag.
        using var staleReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/warehouses/wh-krk-01/purchases");
        staleReq.Headers.TryAddWithoutValidation("If-Match", initialETag);
        staleReq.Content = JsonContent.Create(new BuyWarehouseVehiclesRequest("Krakow-North", [102]));
        using HttpResponseMessage staleResp = await client.SendAsync(staleReq, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, staleResp.StatusCode);
        ProblemDetails? problem = await staleResp.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.NotNull(problem);
        Assert.Equal(409, problem.Status);
    }

    [Fact]
    public async Task BuyVehicles_with_unlicensed_vehicle_returns_422_UnprocessableEntity_ProblemDetails()
    {
        await using var factory = new WarehouseApiFactory();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage getResp = await client.GetAsync(
            "/api/v1/warehouses/wh-krk-01?warehouseName=Krakow-North",
            TestContext.Current.CancellationToken);
        string eTag = getResp.Headers.ETag!.Tag;

        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/warehouses/wh-krk-01/purchases");
        req.Headers.TryAddWithoutValidation("If-Match", eTag);
        req.Content = JsonContent.Create(new BuyWarehouseVehiclesRequest("Krakow-North", [103]));

        using HttpResponseMessage resp = await client.SendAsync(req, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
        ProblemDetails? problem = await resp.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.NotNull(problem);
        Assert.Equal(422, problem.Status);
    }

    [Fact]
    public async Task BuyVehicles_already_sold_vehicle_returns_409_Conflict_ProblemDetails()
    {
        await using var factory = new WarehouseApiFactory();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage getResp = await client.GetAsync(
            "/api/v1/warehouses/wh-krk-01?warehouseName=Krakow-North",
            TestContext.Current.CancellationToken);
        string eTag1 = getResp.Headers.ETag!.Tag;

        using var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/warehouses/wh-krk-01/purchases");
        req1.Headers.TryAddWithoutValidation("If-Match", eTag1);
        req1.Content = JsonContent.Create(new BuyWarehouseVehiclesRequest("Krakow-North", [101]));
        using HttpResponseMessage resp1 = await client.SendAsync(req1, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, resp1.StatusCode);
        string eTag2 = resp1.Headers.ETag!.Tag;

        using var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/v1/warehouses/wh-krk-01/purchases");
        req2.Headers.TryAddWithoutValidation("If-Match", eTag2);
        req2.Content = JsonContent.Create(new BuyWarehouseVehiclesRequest("Krakow-North", [101]));
        using HttpResponseMessage resp2 = await client.SendAsync(req2, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, resp2.StatusCode);
        ProblemDetails? problem = await resp2.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.NotNull(problem);
        Assert.Equal(409, problem.Status);
    }

    [Fact]
    public async Task OpenApi_and_healthz_endpoints_return_200_OK()
    {
        await using var factory = new WarehouseApiFactory();
        using HttpClient client = factory.CreateClient();

        using HttpResponseMessage health = await client.GetAsync("/healthz", TestContext.Current.CancellationToken);
        using HttpResponseMessage openapi = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.OK, openapi.StatusCode);
    }

    private sealed class WarehouseApiFactory : WebApplicationFactory<Program>
    {
        public SpyDomainEventHandler EventSpy { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Storage:Provider", "InMemory");
            builder.UseSetting("Storage:SeedSampleData", "true");
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IDomainEventSubscriber<VehiclePurchasedDomainEvent>>(EventSpy);
            });
        }
    }

    private sealed class SpyDomainEventHandler : IDomainEventSubscriber<VehiclePurchasedDomainEvent>
    {
        public List<VehiclePurchasedDomainEvent> Events { get; } = [];

        public Task HandleAsync(VehiclePurchasedDomainEvent domainEvent, CancellationToken cancellationToken = default)
        {
            Events.Add(domainEvent);
            return Task.CompletedTask;
        }
    }
}
