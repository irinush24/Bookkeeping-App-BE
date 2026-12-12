using System.Net;
using System.Net.Http.Json;
using BookshopApp.Services.Models;

namespace BookshopApp.Api.Tests;

public class RequestEndpointTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static Task<HttpResponseMessage> RequestAsync(HttpClient client, int bookId, string type = "Borrow") =>
        client.PostAsJsonAsync("/api/requests", new { bookId, type });

    [Fact]
    public async Task Customer_creates_borrow_request()
    {
        var bookId = await _factory.AddBookAsync("Dune");
        var client = await _factory.SignedInClientAsync("g-1");

        var response = await RequestAsync(client, bookId);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var request = await response.Content.ReadFromJsonAsync<RequestModel>();
        Assert.Equal("Pending", request!.Status);
        Assert.Equal("Borrow", request.Type);
        Assert.Equal("Dune", request.BookTitle);
        Assert.Equal(_factory.Time.GetUtcNow().UtcDateTime, request.RequestedAt);
    }

    [Fact]
    public async Task Request_with_numeric_type_returns_400()
    {
        var bookId = await _factory.AddBookAsync();
        var client = await _factory.SignedInClientAsync("g-1");

        var response = await client.PostAsJsonAsync("/api/requests", new { bookId, type = 7 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Request_for_unknown_book_returns_404()
    {
        var client = await _factory.SignedInClientAsync("g-1");

        var response = await RequestAsync(client, 999);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Request_when_out_of_stock_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 0);
        var client = await _factory.SignedInClientAsync("g-1");

        var response = await RequestAsync(client, bookId, "Buy");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Second_pending_request_for_same_book_returns_409()
    {
        var bookId = await _factory.AddBookAsync(stock: 5);
        var client = await _factory.SignedInClientAsync("g-1");
        await RequestAsync(client, bookId);

        var response = await RequestAsync(client, bookId, "Buy");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Mine_lists_only_own_requests()
    {
        var dune = await _factory.AddBookAsync("Dune");
        var emma = await _factory.AddBookAsync("Emma");
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        await RequestAsync(ana, dune);
        await RequestAsync(bob, emma);

        var mine = await ana.GetFromJsonAsync<List<RequestModel>>("/api/requests/mine");

        Assert.Equal("Dune", Assert.Single(mine!).BookTitle);
    }

    [Fact]
    public async Task Cancel_pending_request()
    {
        var bookId = await _factory.AddBookAsync();
        var client = await _factory.SignedInClientAsync("g-1");
        var created = await (await RequestAsync(client, bookId)).Content.ReadFromJsonAsync<RequestModel>();

        var response = await client.PostAsync($"/api/requests/{created!.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Cancelled", (await response.Content.ReadFromJsonAsync<RequestModel>())!.Status);
    }

    [Fact]
    public async Task Cancel_twice_returns_409()
    {
        var bookId = await _factory.AddBookAsync();
        var client = await _factory.SignedInClientAsync("g-1");
        var created = await (await RequestAsync(client, bookId)).Content.ReadFromJsonAsync<RequestModel>();
        await client.PostAsync($"/api/requests/{created!.Id}/cancel", null);

        var response = await client.PostAsync($"/api/requests/{created.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Cancel_someone_elses_request_returns_404()
    {
        var bookId = await _factory.AddBookAsync();
        var ana = await _factory.SignedInClientAsync("ana");
        var bob = await _factory.SignedInClientAsync("bob");
        var created = await (await RequestAsync(ana, bookId)).Content.ReadFromJsonAsync<RequestModel>();

        var response = await bob.PostAsync($"/api/requests/{created!.Id}/cancel", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
