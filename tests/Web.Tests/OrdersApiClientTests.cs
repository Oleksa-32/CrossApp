using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Web.Contracts;
using Web.Services;

namespace Web.Tests;

/// <summary>
/// Обробка відповідей Api типізованим клієнтом (завдання 7): 200, 400 з переліком полів, 404, 409,
/// 500, Api не запущений, тайм-аут і скасування сторінкою. Сторінки лише показують ApiResult.
/// </summary>
public sealed class OrdersApiClientTests
{
    private static readonly Uri BaseAddress = new("http://api.test/");

    private static OrdersApiClient Client(StubHandler handler, TimeSpan? timeout = null) =>
        new(new HttpClient(handler) { BaseAddress = BaseAddress, Timeout = timeout ?? TimeSpan.FromSeconds(10) },
            NullLogger<OrdersApiClient>.Instance);

    private static SaveOrderRequest ValidRequest() =>
        new("C-001", null, [new SaveOrderLineRequest("A-100", "Цемент М400", 185.5m, 40)]);

    [Fact]
    public async Task List_BuildsQueryFromContractNames_AndReadsCamelCaseJson()
    {
        var handler = StubHandler.Json(HttpStatusCode.OK, """
            {"items":[{"id":"O-1","customer":"C-001","createdAt":"2026-11-30T10:00:00","status":"Draft",
              "lines":[{"productId":"A-100","productName":"Цемент М400","unitPrice":185.5,"quantity":40,"lineTotal":7420}],
              "total":7420}],"total":1,"page":1,"pageSize":10}
            """);

        ApiResult<PagedResponse<OrderResponse>> result =
            await Client(handler).ListAsync(new OrderListQuery(1, 10, " цемент & пісок ", OrderSortKeys.Descending(OrderSortKeys.Total)));

        Assert.True(result.Ok);
        OrderResponse order = Assert.Single(result.Value!.Items);
        Assert.Equal(("O-1", "C-001", 7420m, 40), (order.Id, order.Customer, order.Total, order.Lines[0].Quantity));
        Uri uri = handler.LastRequest!.RequestUri!;
        Assert.Equal("http://api.test/api/v1/orders", uri.GetLeftPart(UriPartial.Path));
        Assert.Equal("?page=1&pageSize=10&search=%D1%86%D0%B5%D0%BC%D0%B5%D0%BD%D1%82%20%26%20%D0%BF%D1%96%D1%81%D0%BE%D0%BA&sort=-total",
                     uri.Query);
    }

    [Fact]
    public async Task Create_PostsJsonInCamelCase_AndReturnsCreatedOrder()
    {
        var handler = StubHandler.Json(HttpStatusCode.Created,
            """{"id":"O-NEW","customer":"C-001","createdAt":"2026-11-30T10:00:00","status":"Draft","lines":[],"total":0}""");

        ApiResult<OrderResponse> result = await Client(handler).CreateAsync(ValidRequest());

        Assert.True(result.Ok);
        Assert.Equal(201, result.StatusCode);
        Assert.Equal("O-NEW", result.Value!.Id);
        Assert.Equal(HttpMethod.Post, handler.LastRequest!.Method);
        Assert.Contains("\"productName\":\"Цемент М400\"", System.Text.RegularExpressions.Regex.Unescape(handler.LastBody!));
        Assert.Contains("\"customer\":\"C-001\"", handler.LastBody);
    }

    [Fact]
    public async Task Update_IsPut_ToEscapedId()
    {
        var handler = StubHandler.Json(HttpStatusCode.OK,
            """{"id":"O-1","customer":"C-001","createdAt":"2026-11-30T10:00:00","status":"Draft","lines":[],"total":0}""");

        await Client(handler).UpdateAsync("O-1/../x", ValidRequest());

        Assert.Equal(HttpMethod.Put, handler.LastRequest!.Method);
        Assert.Equal("/api/v1/orders/O-1%2F..%2Fx", handler.LastRequest.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Find_404_IsNotFoundResult_NotException()
    {
        ApiResult<OrderResponse> result = await Client(StubHandler.Status(HttpStatusCode.NotFound)).FindAsync("O-404");

        Assert.False(result.Ok);
        Assert.True(result.IsNotFound);
        Assert.Null(result.Value);
        Assert.Equal(OrdersApiClient.NotFoundMessage, result.Message);
    }

    [Fact]
    public async Task Create_400_ReturnsFieldErrorsFromValidationProblem()
    {
        var handler = StubHandler.Json(HttpStatusCode.BadRequest, """
            {"type":"https://tools.ietf.org/html/rfc9110#section-15.5.1","title":"One or more validation errors occurred.",
             "status":400,"errors":{"Customer":["Клієнт обов'язковий."],"Lines[0].Quantity":["Кількість має бути більшою за нуль."]}}
            """, "application/problem+json");

        ApiResult<OrderResponse> result = await Client(handler).CreateAsync(ValidRequest());

        Assert.False(result.Ok);
        Assert.True(result.HasFieldErrors);
        Assert.Equal(OrdersApiClient.ValidationMessage, result.Message);
        Assert.Equal(["Customer", "Lines[0].Quantity"], result.Errors!.Keys.Order());
        Assert.Equal("Клієнт обов'язковий.", result.Errors["Customer"].Single());
    }

    [Fact]
    public async Task Update_409_ShowsDomainDetail_AsGeneralMessage()
    {
        var handler = StubHandler.Json(HttpStatusCode.Conflict,
            """{"title":"Конфлікт із поточним станом замовлення.","status":409,"detail":"Замовлення O-1 вже підтверджено"}""",
            "application/problem+json");

        ApiResult<OrderResponse> result = await Client(handler).UpdateAsync("O-1", ValidRequest());

        Assert.True(result.IsConflict);
        Assert.False(result.HasFieldErrors);
        Assert.Equal("Замовлення O-1 вже підтверджено", result.Message);
    }

    [Fact]
    public async Task ServerError_ShowsCodeAndTraceId_WithoutInternals()
    {
        var handler = StubHandler.Json(HttpStatusCode.InternalServerError,
            """{"title":"Внутрішня помилка сервера.","status":500,"traceId":"00-abc-01"}""", "application/problem+json");

        ApiResult result = await Client(handler).DeleteAsync("O-1");

        Assert.Equal(500, result.StatusCode);
        Assert.Equal("Сервер повернув 500. traceId: 00-abc-01", result.Message);
    }

    [Fact]
    public async Task ErrorWithoutJsonBody_StillGivesReadableMessage()
    {
        ApiResult result = await Client(StubHandler.Json(HttpStatusCode.BadGateway, "<html>proxy</html>", "text/html"))
            .DeleteAsync("O-1");

        Assert.Equal("Сервер повернув 502.", result.Message);
    }

    [Fact]
    public async Task ApiNotRunning_IsUnavailableResult()
    {
        var handler = StubHandler.Throws(new HttpRequestException("Connection refused (localhost:5080)"));

        ApiResult<PagedResponse<OrderResponse>> result = await Client(handler).ListAsync(new OrderListQuery());

        Assert.True(result.IsUnavailable);
        Assert.Null(result.StatusCode);
        Assert.Equal(OrdersApiClient.UnavailableMessage, result.Message);
    }

    [Fact]
    public async Task SlowApi_HitsHttpClientTimeout_AsUnavailable()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        ApiResult result = await Client(handler, TimeSpan.FromMilliseconds(100)).PingAsync();

        Assert.True(result.IsUnavailable);
        Assert.StartsWith("Api не відповів", result.Message);
    }

    [Fact]
    public async Task CancelledByPage_ThrowsOperationCanceled_InsteadOfError()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Client(handler).ListAsync(new OrderListQuery(), cts.Token));
    }

    [Fact]
    public async Task SuccessWithForeignJson_IsReportedAsContractMismatch()
    {
        ApiResult<PagedResponse<OrderResponse>> result =
            await Client(StubHandler.Json(HttpStatusCode.OK, "[1,2,3]")).ListAsync(new OrderListQuery());

        Assert.False(result.Ok);
        Assert.Equal("Api повернув дані в неочікуваному форматі.", result.Message);
    }
}
