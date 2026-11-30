extern alias ApiHost;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Web.Components.Shared;
using Web.Contracts;
using Web.Services;
using ApiProgram = ApiHost::Program;

namespace Web.Tests;

/// <summary>
/// Контрактний тест «Web ↔ Api»: справжній OrdersApiClient з Web ходить у справжній Api (маршрути,
/// FluentValidation, EF Core + SQLite) в пам'яті процесу. Перевіряє те, що інакше видно лише в
/// браузері: назви полів JSON збігаються, ключі помилок 400 лягають на поля форми, 404/409 доходять
/// до сторінки, а сортування й пошук виконує сервер. Окремий файл SQLite на кожен тест.
/// </summary>
public sealed class WebToApiContractTests : IDisposable
{
    private readonly string _database = Path.Combine(Path.GetTempPath(), $"crossapp-web-tests-{Guid.NewGuid():N}.db");
    private readonly WebApplicationFactory<ApiProgram> _api;
    private readonly OrdersApiClient _client;

    public WebToApiContractTests()
    {
        _api = new WebApplicationFactory<ApiProgram>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");   // міграції застосовуються під час старту
            builder.UseSetting("ConnectionStrings:AppDb", $"Data Source={_database}");
        });
        // Той самий HttpClient, що й у Program.cs Web: BaseAddress з "/" у кінці, відносні шляхи.
        HttpClient http = _api.CreateClient();
        http.BaseAddress = new Uri(http.BaseAddress!, "/");
        _client = new OrdersApiClient(http, NullLogger<OrdersApiClient>.Instance);
    }

    public void Dispose()
    {
        _api.Dispose();
        SqliteConnection.ClearAllPools();
        foreach (string suffix in new[] { "", "-wal", "-shm" })
            File.Delete(_database + suffix);
    }

    private static OrderFormModel Form(string customer, decimal price, int quantity = 1, string product = "Цемент М400") => new()
    {
        Customer = customer,
        Lines = [new OrderLineFormModel { ProductId = "A-100", ProductName = product, UnitPrice = price, Quantity = quantity }]
    };

    [Fact]
    public async Task EmptyList_ThenCreate_ThenListShowsSumAndDate()
    {
        ApiResult<PagedResponse<OrderResponse>> empty = await _client.ListAsync(new OrderListQuery());
        Assert.True(empty.Ok);
        Assert.Equal(0, empty.Value!.Total);

        ApiResult<OrderResponse> created = await _client.CreateAsync(Form("C-001", 185.5m, 40).ToRequest());
        ApiResult<PagedResponse<OrderResponse>> list = await _client.ListAsync(new OrderListQuery());

        Assert.Equal(201, created.StatusCode);
        OrderResponse row = Assert.Single(list.Value!.Items);
        Assert.Equal((created.Value!.Id, "C-001", 7420m, OrderStatuses.Draft), (row.Id, row.Customer, row.Total, row.Status));
        Assert.NotEqual(default, row.CreatedAt);
    }

    [Fact]
    public async Task Edit_LoadsThroughForm_AndPutChangesValue()
    {
        OrderResponse created = (await _client.CreateAsync(Form("C-001", 100m, 2).ToRequest())).Value!;

        // Як сторінка OrderEdit: GET → модель форми → зміна → PUT (createdAt іде назад без змін).
        OrderFormModel form = OrderFormModel.From((await _client.FindAsync(created.Id)).Value!);
        form.Lines[0].Quantity = 5;
        ApiResult<OrderResponse> updated = await _client.UpdateAsync(created.Id, form.ToRequest());

        Assert.True(updated.Ok, updated.Message);
        Assert.Equal(500m, (await _client.FindAsync(created.Id)).Value!.Total);
    }

    [Fact]
    public async Task InvalidForm_400Keys_ResolveToFormFields()
    {
        OrderFormModel form = Form("C 001!", 185m, -1, product: "");   // пробіл і "!" заборонені лише на сервері

        ApiResult<OrderResponse> result = await _client.CreateAsync(form.ToRequest());

        Assert.Equal(400, result.StatusCode);
        Assert.Equal(OrdersApiClient.ValidationMessage, result.Message);
        var fields = result.Errors!.Keys.Select(key => ServerValidator.Resolve(form, key).Field).ToList();
        Assert.Contains(fields, field => ReferenceEquals(field.Model, form) && field.FieldName == "Customer");
        Assert.Contains(fields, field => ReferenceEquals(field.Model, form.Lines[0]) && field.FieldName == "Quantity");
        Assert.Contains(fields, field => ReferenceEquals(field.Model, form.Lines[0]) && field.FieldName == "ProductName");
        Assert.DoesNotContain(fields, field => field.FieldName == "");   // жодного ключа, якого форма не знає
    }

    [Fact]
    public async Task MissingId_Is404_ForFindUpdateAndDelete()
    {
        Assert.True((await _client.FindAsync("O-NOPE")).IsNotFound);
        Assert.True((await _client.UpdateAsync("O-NOPE", Form("C-001", 1m).ToRequest())).IsNotFound);
        Assert.True((await _client.DeleteAsync("O-NOPE")).IsNotFound);
    }

    [Fact]
    public async Task ConfirmedOrder_Edit_Is409_WithDomainMessage()
    {
        OrderResponse created = (await _client.CreateAsync(Form("C-001", 10m).ToRequest())).Value!;
        Assert.True((await _client.ConfirmAsync(created.Id)).Ok);

        ApiResult<OrderResponse> result = await _client.UpdateAsync(created.Id, Form("C-002", 10m).ToRequest());

        Assert.True(result.IsConflict);
        Assert.Contains("підтверджено", result.Message);
    }

    [Fact]
    public async Task Delete_RemovesOrder_AndListUpdates()
    {
        OrderResponse keep = (await _client.CreateAsync(Form("C-001", 10m).ToRequest())).Value!;
        OrderResponse drop = (await _client.CreateAsync(Form("C-002", 20m).ToRequest())).Value!;

        ApiResult deleted = await _client.DeleteAsync(drop.Id);
        PagedResponse<OrderResponse> list = (await _client.ListAsync(new OrderListQuery())).Value!;

        Assert.Equal(204, deleted.StatusCode);
        Assert.Equal([keep.Id], list.Items.Select(order => order.Id));
    }

    [Fact]
    public async Task SearchAndSort_AreDoneByApi()
    {
        await _client.CreateAsync(Form("C-001", 24999m, product: "Ноутбук Lenovo").ToRequest());
        await _client.CreateAsync(Form("C-002", 450.5m, 2, product: "Мишка").ToRequest());
        await _client.CreateAsync(Form("C-003", 12m, 10, product: "Ноутбук-підставка").ToRequest());

        PagedResponse<OrderResponse> found = (await _client.ListAsync(
            new OrderListQuery(Search: "НОУТБУК", Sort: OrderSortKeys.Total))).Value!;
        PagedResponse<OrderResponse> firstPage = (await _client.ListAsync(
            new OrderListQuery(PageSize: 2, Sort: OrderSortKeys.Descending(OrderSortKeys.Total)))).Value!;

        Assert.Equal(["C-003", "C-001"], found.Items.Select(order => order.Customer));
        Assert.Equal(3, firstPage.Total);
        Assert.Equal(["C-001", "C-002"], firstPage.Items.Select(order => order.Customer));
    }

    [Fact]
    public async Task AllSortKeysOfContract_AreAcceptedByApi()
    {
        foreach (string key in OrderSortKeys.All)
            Assert.True((await _client.ListAsync(new OrderListQuery(Sort: key))).Ok, key);
    }
}
