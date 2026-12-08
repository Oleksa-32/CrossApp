using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Core.Abstractions;
using Core.Domain;
using Microsoft.AspNetCore.Hosting;

namespace Api.Tests;

/// <summary>
/// Інтеграційні тести HTTP-контракту (додаткове завдання 4): статус-коди, заголовок Location,
/// формат ProblemDetails і відсутність внутрішніх деталей у помилках.
/// </summary>
public sealed class OrderEndpointsTests : IDisposable
{
    private const string Route = "/api/v1/orders";
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    private readonly ApiFactory _factory = new();
    private readonly HttpClient _client;

    public OrderEndpointsTests() => _client = _factory.CreateClient();

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private static SaveOrderRequest ValidRequest(string customer = "C-001", int quantity = 2) =>
        new(customer, null, [new SaveOrderLineRequest("P-001", "Ноутбук", 1000m, quantity)]);

    private async Task<OrderResponse> CreateAsync(SaveOrderRequest? request = null)
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(Route, request ?? ValidRequest());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<OrderResponse>(Json))!;
    }

    [Fact]
    public async Task Post_Returns201_AndGetByLocation_Returns200()
    {
        HttpResponseMessage created = await _client.PostAsJsonAsync(Route, ValidRequest());

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Uri location = Assert.IsType<Uri>(created.Headers.Location);
        OrderResponse body = (await created.Content.ReadFromJsonAsync<OrderResponse>(Json))!;
        Assert.Equal($"{Route}/{body.Id}", location.OriginalString);
        Assert.Equal("Draft", body.Status);
        Assert.Equal(2000m, body.Total);

        HttpResponseMessage fetched = await _client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        OrderResponse again = (await fetched.Content.ReadFromJsonAsync<OrderResponse>(Json))!;
        Assert.Equal(body.Id, again.Id);
        Assert.Equal("C-001", again.Customer);
    }

    [Fact]
    public async Task CrudCycle_AfterDelete_GetReturns404()
    {
        OrderResponse created = await CreateAsync();

        HttpResponseMessage put = await _client.PutAsJsonAsync($"{Route}/{created.Id}", ValidRequest("C-002", quantity: 5));
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        OrderResponse replaced = (await put.Content.ReadFromJsonAsync<OrderResponse>(Json))!;
        Assert.Equal(("C-002", 5000m, created.CreatedAt), (replaced.Customer, replaced.Total, replaced.CreatedAt));

        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync($"{Route}/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Route}/{created.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.DeleteAsync($"{Route}/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task Put_MissingOrder_Returns404()
    {
        HttpResponseMessage response = await _client.PutAsJsonAsync($"{Route}/O-404", ValidRequest());
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Post_InvalidFields_Returns400_WithErrorPerField()
    {
        var request = new SaveOrderRequest("", null, [new SaveOrderLineRequest("P-001", "", -5m, 0)]);

        HttpResponseMessage response = await _client.PostAsJsonAsync(Route, request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Dictionary<string, string[]> errors = await ReadErrorsAsync(response);
        Assert.Equal(
            ["Customer", "Lines[0].ProductName", "Lines[0].Quantity", "Lines[0].UnitPrice"],
            errors.Keys.Order());
    }

    [Fact]
    public async Task Post_EmptyLines_Returns400_ForLines()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync(Route, new SaveOrderRequest("C-001", null, []));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(["Lines"], (await ReadErrorsAsync(response)).Keys);
    }

    [Theory]
    [InlineData("")]                                                                             // порожнє тіло
    [InlineData("{ not json")]                                                                   // кривий JSON
    [InlineData("""{"customer":"C-1","lines":[{"productId":"P-1","productName":"X","unitPrice":1,"quantity":"abc"}]}""")]
    public async Task Post_UnreadableBody_Returns400_WithoutInternals(string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        HttpResponseMessage response = await _client.PostAsync(Route, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        string text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", text);
        Assert.DoesNotContain(" at ", text);
        Assert.Contains("\"status\":400", text);
    }

    [Fact]
    public async Task Post_WithoutContentType_Returns415()
    {
        using var content = new StringContent("{}", Encoding.UTF8, "text/plain");
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await _client.PostAsync(Route, content)).StatusCode);
    }

    [Fact]
    public async Task ConfirmTwice_Returns409_WithDomainMessage()
    {
        OrderResponse created = await CreateAsync();

        Assert.Equal(HttpStatusCode.OK, (await _client.PostAsync($"{Route}/{created.Id}/confirm", null)).StatusCode);
        HttpResponseMessage again = await _client.PostAsync($"{Route}/{created.Id}/confirm", null);

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        JsonElement problem = await again.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(409, problem.GetProperty("status").GetInt32());
        Assert.Contains("вже підтверджено", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Put_ConfirmedOrder_Returns409_AndKeepsOrder()
    {
        OrderResponse created = await CreateAsync();
        await _client.PostAsync($"{Route}/{created.Id}/confirm", null);

        HttpResponseMessage put = await _client.PutAsJsonAsync($"{Route}/{created.Id}", ValidRequest(quantity: 9));

        Assert.Equal(HttpStatusCode.Conflict, put.StatusCode);
        OrderResponse stored = (await _client.GetFromJsonAsync<OrderResponse>($"{Route}/{created.Id}", Json))!;
        Assert.Equal(("Confirmed", 2000m), (stored.Status, stored.Total));
    }

    [Fact]
    public async Task Total_ReturnsSumAndCurrency()
    {
        OrderResponse created = await CreateAsync(ValidRequest(quantity: 3));

        OrderTotalResponse total = (await _client.GetFromJsonAsync<OrderTotalResponse>($"{Route}/{created.Id}/total", Json))!;

        Assert.Equal(new OrderTotalResponse(created.Id, 1, 3000m, "UAH"), total);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"{Route}/O-404/total")).StatusCode);
    }

    [Fact]
    public async Task List_ReturnsPageAndTotal_FilteredBySearch()
    {
        for (int i = 1; i <= 3; i++)
            await CreateAsync(ValidRequest("C-AAA"));
        await CreateAsync(ValidRequest("C-BBB"));

        PagedResponse<OrderResponse> page =
            (await _client.GetFromJsonAsync<PagedResponse<OrderResponse>>($"{Route}?page=2&pageSize=2&search=aaa", Json))!;

        Assert.Equal((3, 2, 2), (page.Total, page.Page, page.PageSize));
        OrderResponse only = Assert.Single(page.Items);
        Assert.Equal("C-AAA", only.Customer);
    }

    [Theory]
    [InlineData("page=0", "Page")]
    [InlineData("pageSize=101", "PageSize")]
    public async Task List_InvalidPaging_Returns400(string query, string field)
    {
        HttpResponseMessage response = await _client.GetAsync($"{Route}?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, (await ReadErrorsAsync(response)).Keys);
    }

    [Fact]
    public async Task UnexpectedError_Returns500_WithoutDetails()
    {
        _factory.Store = new ThrowingStore();

        HttpResponseMessage response = await _client.GetAsync($"{Route}/O-1");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        string text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Exception", text);
        Assert.DoesNotContain("секретний", text);
        Assert.Contains("traceId", text);
    }

    [Fact]
    public async Task Data_SurvivesApiRestart_OnTheSameDatabaseFile()
    {
        OrderResponse created = await CreateAsync();

        // Новий хост Api над тим самим файлом SQLite — аналог Ctrl+C і повторного dotnet run.
        using var restarted = new ApiFactory();
        using var sameFile = restarted.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:AppDb", $"Data Source={_factory.DatabasePath}"));
        using HttpClient client = sameFile.CreateClient();

        OrderResponse? again = await client.GetFromJsonAsync<OrderResponse>($"{Route}/{created.Id}", Json);
        Assert.Equal(created.Id, again?.Id);
        Assert.Equal(created.Total, again?.Total);
    }

    [Fact]
    public async Task UniqueViolationInDatabase_Returns409_NotRawSqliteError()
    {
        _factory.Store = new DuplicateKeyStore();

        HttpResponseMessage response = await _client.PostAsJsonAsync(Route, ValidRequest());

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        string text = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("UNIQUE", text);
        Assert.DoesNotContain("Orders", text);
    }

    [Fact]
    public async Task OpenApi_InDevelopment_DescribesAllRoutes()
    {
        string document = await _client.GetStringAsync("/openapi/v1.json");

        Assert.Contains("\"/api/v1/orders\"", document);
        Assert.Contains("\"/api/v1/orders/{id}\"", document);
        Assert.Contains("\"/api/v1/orders/{id}/total\"", document);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/scalar/v1")).StatusCode);
    }

    [Fact]   // лабораторна 13, додаткове завдання 3: версія в шляху, неверсійованого маршруту немає
    public async Task UnversionedRoute_Returns404_VersionedReturns200()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/api/v1/orders")).StatusCode);
    }

    [Fact]
    public async Task OpenApiAndScalar_InProduction_Return404()
    {
        using var production = _factory.WithWebHostBuilder(builder => builder.UseEnvironment("Production"));
        using HttpClient client = production.CreateClient();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/openapi/v1.json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/scalar/v1")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    private static async Task<Dictionary<string, string[]>> ReadErrorsAsync(HttpResponseMessage response)
    {
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        return problem.GetProperty("errors").Deserialize<Dictionary<string, string[]>>(Json)!;
    }

    /// <summary>Сховище, що завжди падає: перевірка, що деталі винятку не доходять до клієнта.</summary>
    private sealed class ThrowingStore : IAsyncOrderStore
    {
        private static InvalidOperationException Boom() => new InvalidOperationException("секретний шлях /Users/admin/db");

        public Task<PagedResult<Order>> QueryAsync(OrderPageQuery query, CancellationToken ct = default) => throw Boom();
        public Task<Order?> GetByIdAsync(string id, CancellationToken ct = default) => throw Boom();
        public Task AddAsync(Order item, CancellationToken ct = default) => throw Boom();
        public Task UpdateAsync(Order item, CancellationToken ct = default) => throw Boom();
        public Task<bool> RemoveAsync(string id, CancellationToken ct = default) => throw Boom();
    }

    /// <summary>Сховище, що на AddAsync поводиться як EfOrderStore при дублі ключа: доменний виняток з Core.
    /// Api.Tests більше не потребує ні EF, ні Microsoft.Data.Sqlite — Api про них не знає (лабораторна 13).</summary>
    private sealed class DuplicateKeyStore : IAsyncOrderStore
    {
        public Task<PagedResult<Order>> QueryAsync(OrderPageQuery query, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<Order?> GetByIdAsync(string id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task UpdateAsync(Order item, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> RemoveAsync(string id, CancellationToken ct = default) => throw new NotSupportedException();

        public Task AddAsync(Order item, CancellationToken ct = default) =>
            throw new Core.DuplicateOrderException(item.Id,
                new InvalidOperationException("UNIQUE constraint failed: Orders.Id"));
    }
}
