using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Core.Abstractions;
using Core.Domain;
using Microsoft.AspNetCore.Hosting;

namespace Api.Tests;

/// <summary>
/// Лабораторна 13, завдання 2: один формат помилки на межі Api. Клієнт (Web) розбирає ОДНУ
/// структуру — ProblemDetails (RFC 9457) з Content-Type application/problem+json — для будь-якого коду.
/// </summary>
public sealed class ErrorContractTests : IDisposable
{
    private static readonly string Route = "/" + OrderQuery.Route;
    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public ErrorContractTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static void AssertProblemShape(JsonElement problem, int status, string instance)
    {
        Assert.Equal(status, problem.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("type").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(problem.GetProperty("title").GetString()));
        Assert.Equal(instance, problem.GetProperty("instance").GetString());
        Assert.True(problem.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task InvalidBody_Returns400_ProblemDetailsWithErrors()
    {
        var request = new SaveOrderRequest("", null, [new SaveOrderLineRequest("P-1", "Цемент", 185m, -1)]);

        HttpResponseMessage response = await _client.PostAsJsonAsync(Route, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement problem = await ReadProblemAsync(response);
        AssertProblemShape(problem, 400, Route);
        JsonElement errors = problem.GetProperty("errors");
        Assert.True(errors.TryGetProperty("Customer", out _));
        Assert.True(errors.TryGetProperty("Lines[0].Quantity", out _));
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("GET", "/total")]
    [InlineData("DELETE", "")]
    [InlineData("POST", "/confirm")]
    public async Task MissingId_Returns404_InTheSameFormat_WithIdInDetail(string method, string suffix)
    {
        string url = $"{Route}/O-NOPE0000{suffix}";

        HttpResponseMessage response = await _client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        JsonElement problem = await ReadProblemAsync(response);
        AssertProblemShape(problem, 404, url);
        Assert.Contains("O-NOPE0000", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task UnknownRoute_Returns404_ProblemDetails_NotEmptyBody()
    {
        HttpResponseMessage response = await _client.GetAsync("/api/v1/nothing-here");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        AssertProblemShape(await ReadProblemAsync(response), 404, "/api/v1/nothing-here");
    }

    [Fact]
    public async Task UnexpectedError_InProduction_Returns500_WithoutStackTrace()
    {
        _factory.Store = new FailingStore();
        using var production = _factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using HttpClient client = production.CreateClient();

        HttpResponseMessage response = await client.GetAsync($"{Route}/O-1");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        string text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("   at ", text);            // рядки стека виклику
        Assert.DoesNotContain("FailingStore", text);
        Assert.DoesNotContain("/Users/", text);
        AssertProblemShape(JsonDocument.Parse(text).RootElement, 500, $"{Route}/O-1");
    }

    [Fact]
    public async Task SuccessBody_UsesCamelCase()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(Route,
            new SaveOrderRequest("C-001", null, [new SaveOrderLineRequest("P-1", "Цемент", 185.5m, 40)]));

        string json = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"customer\":", json);
        Assert.Contains("\"lineTotal\":", json);
        Assert.Contains("\"total\":7420", json);   // суму рахує Core, клієнт її не надсилає
        Assert.DoesNotContain("\"Customer\":", json);
    }

    private sealed class FailingStore : IAsyncOrderStore
    {
        private static InvalidOperationException Boom() => new("FailingStore: секретний шлях /Users/admin/db");

        public Task<PagedResult<Order>> QueryAsync(OrderPageQuery query, CancellationToken ct = default) => throw Boom();
        public Task<Order?> GetByIdAsync(string id, CancellationToken ct = default) => throw Boom();
        public Task AddAsync(Order item, CancellationToken ct = default) => throw Boom();
        public Task UpdateAsync(Order item, CancellationToken ct = default) => throw Boom();
        public Task<bool> RemoveAsync(string id, CancellationToken ct = default) => throw Boom();
    }
}
