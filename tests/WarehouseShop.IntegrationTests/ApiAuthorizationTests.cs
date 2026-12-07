using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using WarehouseShop.Api.Endpoints;
using WarehouseShop.Application.Warehouses;

namespace WarehouseShop.IntegrationTests;

/// <summary>
/// The API is a resource server: catalog reads are public, buying and "my purchases" need a valid access
/// token for this API, and the buyer is taken from the token, never from the request body.
/// </summary>
public sealed class ApiAuthorizationTests : IAsyncDisposable
{
    private readonly WebApplicationFactory<Program> _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseSetting("Storage:Provider", "InMemory");
        builder.UseSetting("Storage:SeedSampleData", "true");
        builder.UseTestTokens();
    });

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Catalog_reads_are_public()
    {
        using HttpClient anonymous = _factory.CreateClient();

        using HttpResponseMessage list = await anonymous.GetAsync(new Uri("/api/v1/warehouses", UriKind.Relative), Ct);
        using HttpResponseMessage detail = await anonymous.GetAsync(new Uri("/api/v1/warehouses/wh-krk-01", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
    }

    [Fact]
    public async Task Buying_without_a_token_is_401()
    {
        using HttpClient anonymous = _factory.CreateClient();

        using HttpResponseMessage response = await BuyAsync(anonymous, await GetETagAsync(anonymous), 101);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("other-api", 5)]    // token minted for a different API
    [InlineData("warehouse-api", -1)] // expired
    public async Task Buying_with_an_unacceptable_token_is_401(string audience, int lifetimeMinutes)
    {
        using HttpClient client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", TestTokens.Create("alice", audience, TimeSpan.FromMinutes(lifetimeMinutes)));

        using HttpResponseMessage response = await BuyAsync(client, await GetETagAsync(client), 101);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Purchases_are_recorded_for_the_token_subject_and_visible_only_to_them()
    {
        using HttpClient alice = _factory.CreateClientAs("alice");
        using HttpClient bob = _factory.CreateClientAs("bob");

        using HttpResponseMessage bought = await BuyAsync(alice, await GetETagAsync(alice), 101);
        Assert.Equal(HttpStatusCode.OK, bought.StatusCode);

        var alicePurchases = await alice.GetFromJsonAsync<List<MyPurchaseDto>>("/api/v1/purchases/me", Ct);
        var bobPurchases = await bob.GetFromJsonAsync<List<MyPurchaseDto>>("/api/v1/purchases/me", Ct);

        MyPurchaseDto purchase = Assert.Single(alicePurchases!);
        Assert.Equal(("wh-krk-01", 101), (purchase.WarehouseId, purchase.Vehicle.Id));
        Assert.Empty(bobPurchases!);
    }

    [Fact]
    public async Task My_purchases_without_a_token_is_401()
    {
        using HttpClient anonymous = _factory.CreateClient();

        using HttpResponseMessage response = await anonymous.GetAsync(new Uri("/api/v1/purchases/me", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task The_public_catalog_does_not_reveal_who_bought_a_vehicle()
    {
        using HttpClient alice = _factory.CreateClientAs("alice");
        using HttpResponseMessage bought = await BuyAsync(alice, await GetETagAsync(alice), 101);
        Assert.Equal(HttpStatusCode.OK, bought.StatusCode);

        using HttpClient anonymous = _factory.CreateClient();
        string json = await anonymous.GetStringAsync(new Uri("/api/v1/warehouses/wh-krk-01", UriKind.Relative), Ct);

        Assert.DoesNotContain("alice", json, StringComparison.Ordinal);
        Assert.DoesNotContain("buyer", json, StringComparison.OrdinalIgnoreCase);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<string> GetETagAsync(HttpClient client)
    {
        using HttpResponseMessage detail = await client.GetAsync(new Uri("/api/v1/warehouses/wh-krk-01", UriKind.Relative), Ct);
        return detail.Headers.ETag!.Tag;
    }

    private static async Task<HttpResponseMessage> BuyAsync(HttpClient client, string etag, int vehicleId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/warehouses/wh-krk-01/purchases", UriKind.Relative))
        {
            Content = JsonContent.Create(new BuyWarehouseVehiclesRequest([vehicleId])),
        };
        request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(etag));
        return await client.SendAsync(request, Ct);
    }
}
