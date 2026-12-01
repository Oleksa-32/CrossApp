using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Api.Tests;

/// <summary>
/// Лабораторна 12: те, що Api додав для Blazor-клієнта, — CORS для браузерних клієнтів з origin Web,
/// сортування на сервері (sort) і виправлена перевірка дати, яку форма редагування надсилає назад.
/// </summary>
public sealed class WebClientSupportTests : IDisposable
{
    private const string Route = "/api/v1/orders";
    private const string WebOrigin = "http://localhost:5090";
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private static SaveOrderRequest Request(string customer, decimal price, int quantity = 1) =>
        new(customer, null, [new SaveOrderLineRequest("P-001", "Товар", price, quantity)]);

    private static async Task<OrderResponse> CreateAsync(HttpClient client, SaveOrderRequest request)
    {
        HttpResponseMessage response = await client.PostAsJsonAsync(Route, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderResponse>(Json))!;
    }

    private static HttpRequestMessage Preflight(string origin, string method = "PUT") => new(HttpMethod.Options, Route)
    {
        Headers =
        {
            { "Origin", origin },
            { "Access-Control-Request-Method", method },
            { "Access-Control-Request-Headers", "content-type" }
        }
    };

    [Fact]
    public async Task Cors_PreflightFromWebOrigin_IsAllowed()
    {
        HttpResponseMessage response = await _factory.CreateClient().SendAsync(Preflight(WebOrigin));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(WebOrigin, Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains("PUT", response.Headers.GetValues("Access-Control-Allow-Methods").Single());
    }

    [Theory]
    [InlineData("http://evil.example")]
    [InlineData("http://localhost:5091")]   // інший порт — інший origin
    [InlineData("https://localhost:5090")]  // інша схема — теж
    public async Task Cors_OtherOrigin_GetsNoAllowHeader(string origin)
    {
        HttpResponseMessage response = await _factory.CreateClient().SendAsync(Preflight(origin));

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Cors_SimpleGetFromWebOrigin_ExposesLocationAndAllowsOrigin()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Route) { Headers = { { "Origin", WebOrigin } } };

        HttpResponseMessage response = await _factory.CreateClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WebOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
    }

    [Fact]
    public async Task Cors_OriginComesFromConfiguration()
    {
        _factory.Settings["Cors:WebOrigin"] = "https://web.example.com";

        HttpResponseMessage allowed = await _factory.CreateClient().SendAsync(Preflight("https://web.example.com"));
        HttpResponseMessage local = await _factory.CreateClient().SendAsync(Preflight(WebOrigin));

        Assert.True(allowed.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(local.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Theory]
    [InlineData("total", new[] { "C-CHEAP", "C-MID", "C-RICH" })]
    [InlineData("-total", new[] { "C-RICH", "C-MID", "C-CHEAP" })]
    [InlineData("customer", new[] { "C-CHEAP", "C-MID", "C-RICH" })]
    [InlineData("-CUSTOMER", new[] { "C-RICH", "C-MID", "C-CHEAP" })]   // регістр ключа не важливий
    public async Task List_SortsOnServer(string sort, string[] expected)
    {
        HttpClient client = _factory.CreateClient();
        await CreateAsync(client, Request("C-MID", 450.50m, 2));
        await CreateAsync(client, Request("C-RICH", 24999m));
        await CreateAsync(client, Request("C-CHEAP", 12m));

        PagedResponse<OrderResponse> page =
            (await client.GetFromJsonAsync<PagedResponse<OrderResponse>>($"{Route}?sort={sort}", Json))!;

        Assert.Equal(expected, page.Items.Select(order => order.Customer));
    }

    [Fact]
    public async Task List_UnknownSort_Returns400_ForSortField()
    {
        HttpResponseMessage response = await _factory.CreateClient().GetAsync($"{Route}?sort=price");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.True(problem.GetProperty("errors").TryGetProperty("Sort", out _));
    }

    [Fact]
    public async Task Put_WithCreatedAtFromGet_Returns200_InServerTimeZoneAheadOfUtc()
    {
        // Регресія: дата створення локальна (GetLocalNow), а «зараз» для перевірки бралося в UTC.
        // На сервері з UTC+3 щойно створене замовлення «було в майбутньому», і форма редагування,
        // що надсилає createdAt назад без змін, отримувала 400.
        _factory.Clock = new ZoneTimeProvider(TimeSpan.FromHours(3));
        HttpClient client = _factory.CreateClient();
        OrderResponse created = await CreateAsync(client, Request("C-001", 100m));

        HttpResponseMessage put = await client.PutAsJsonAsync($"{Route}/{created.Id}",
            new SaveOrderRequest("C-001", created.CreatedAt, [new SaveOrderLineRequest("P-001", "Товар", 100m, 2)]));

        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
    }

    [Fact]
    public async Task Post_CreatedAtTomorrow_StillReturns400()
    {
        HttpClient client = _factory.CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(Route,
            new SaveOrderRequest("C-001", DateTime.Now.AddDays(1), [new SaveOrderLineRequest("P-001", "Товар", 1m, 1)]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>Системний годинник із заданим зсувом місцевого часу від UTC.</summary>
    private sealed class ZoneTimeProvider(TimeSpan offset) : TimeProvider
    {
        private readonly TimeZoneInfo _zone =
            TimeZoneInfo.CreateCustomTimeZone("Test zone", offset, "Test zone", "Test zone");

        public override TimeZoneInfo LocalTimeZone => _zone;
    }
}
