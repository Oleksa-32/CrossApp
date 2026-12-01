using System.Security.Cryptography;
using Api.Mapping;
using Api.Validation;
using Core.Abstractions;
using Core.Configuration;
using Core.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;

namespace Api.Endpoints;

/// <summary>
/// Маршрути ресурсу «замовлення». Обробники — тонкі: прийняти DTO, викликати домен і сховище,
/// змапити результат у DTO. Сховище, годинник і налаштування приходять параметрами делегата з DI
/// (завдання 6), CancellationToken — це HttpContext.RequestAborted. TypedResults і Results&lt;…&gt;
/// дають компілятору перевірку набору відповідей, а OpenAPI — їхні коди без атрибутів.
/// </summary>
public static class OrderEndpoints
{
    /// <summary>/api/v1/orders — з того самого рядка, що й у Web (CrossApp.Contracts.OrderQuery.Route).</summary>
    public const string Route = "/" + OrderQuery.Route;

    public static RouteGroupBuilder MapOrders(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup(Route).WithTags("Orders");

        group.MapGet("/", ListAsync)
            .WithName("ListOrders")
            .WithSummary("Сторінка замовлень з пошуком")
            .AddEndpointFilter<ValidationFilter<ListOrdersQuery>>()
            .ProducesValidationProblem()
            .AddOpenApiOperationTransformer(DescribeQueryParameters);

        group.MapGet("/{id}", GetAsync)
            .WithName("GetOrder")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Замовлення за номером");

        group.MapGet("/{id}/total", GetTotalAsync)
            .WithName("GetOrderTotal")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Сума замовлення (маршрут варіанта)");

        group.MapPost("/", CreateAsync)
            .WithName("CreateOrder")
            .WithSummary("Створити замовлення-чернетку")
            .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>()
            .ProducesValidationProblem();

        group.MapPut("/{id}", ReplaceAsync)
            .WithName("ReplaceOrder")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Повністю замінити чернетку")
            .AddEndpointFilter<ValidationFilter<SaveOrderRequest>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status409Conflict)
            .AddOpenApiOperationTransformer(DescribeConflict("змінити можна лише чернетку (Draft)"));

        group.MapDelete("/{id}", DeleteAsync)
            .WithName("DeleteOrder")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Видалити замовлення");

        // Зміни стану — POST на дію, а не GET: GET не має змінювати дані.
        group.MapPost("/{id}/confirm", ConfirmAsync)
            .WithName("ConfirmOrder")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Підтвердити чернетку")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .AddOpenApiOperationTransformer(DescribeConflict("замовлення вже підтверджене/скасоване або порожнє"));

        group.MapPost("/{id}/cancel", CancelAsync)
            .WithName("CancelOrder")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Скасувати замовлення")
            .ProducesProblem(StatusCodes.Status409Conflict)
            .AddOpenApiOperationTransformer(DescribeConflict("замовлення вже скасоване"));

        return group;
    }

    public static async Task<Ok<PagedResponse<OrderResponse>>> ListAsync(
        [AsParameters] ListOrdersQuery query, IAsyncOrderStore store, CancellationToken ct)
    {
        PagedResult<Order> page = await store.QueryAsync(query.ToQuery(), ct);
        return TypedResults.Ok(page.ToResponse());
    }

    public static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> GetAsync(
        string id, IAsyncOrderStore store, CancellationToken ct) =>
        await store.GetByIdAsync(id, ct) is { } found
            ? TypedResults.Ok(found.ToResponse())
            : NotFoundProblem(id);

    public static async Task<Results<Ok<OrderTotalResponse>, ProblemHttpResult>> GetTotalAsync(
        string id, IAsyncOrderStore store, IOptions<OrdersOptions> orders, CancellationToken ct) =>
        await store.GetByIdAsync(id, ct) is { } found
            ? TypedResults.Ok(new OrderTotalResponse(found.Id, found.Lines.Count, found.Total, orders.Value.Currency))
            : NotFoundProblem(id);

    // 201 Created: заголовок Location веде на щойно створений ресурс, тіло — його представлення.
    public static async Task<Created<OrderResponse>> CreateAsync(
        SaveOrderRequest request, IAsyncOrderStore store, TimeProvider clock, CancellationToken ct)
    {
        Order created = request.ToNewOrder(NewId(), clock.GetLocalNow().DateTime);
        await store.AddAsync(created, ct);
        return TypedResults.Created($"{Route}/{created.Id}", created.ToResponse());
    }

    // PUT замінює стан повністю: get-only поля сутності не мутуються, створюється нова валідна
    // версія з тим самим id. Повтор того самого PUT дає той самий результат — ідемпотентність.
    public static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> ReplaceAsync(
        string id, SaveOrderRequest request, IAsyncOrderStore store, CancellationToken ct)
    {
        if (await store.GetByIdAsync(id, ct) is not { } existing)
            return NotFoundProblem(id);

        Order replacement = request.ToRevisionOf(existing);   // не чернетка → DomainException → 409
        await store.UpdateAsync(replacement, ct);
        return TypedResults.Ok(replacement.ToResponse());
    }

    public static async Task<Results<NoContent, ProblemHttpResult>> DeleteAsync(
        string id, IAsyncOrderStore store, CancellationToken ct) =>
        await store.RemoveAsync(id, ct)
            ? TypedResults.NoContent()
            : NotFoundProblem(id);

    public static Task<Results<Ok<OrderResponse>, ProblemHttpResult>> ConfirmAsync(
        string id, IAsyncOrderStore store, CancellationToken ct) =>
        ChangeStateAsync(id, store, order => order.Confirm(), ct);

    public static Task<Results<Ok<OrderResponse>, ProblemHttpResult>> CancelAsync(
        string id, IAsyncOrderStore store, CancellationToken ct) =>
        ChangeStateAsync(id, store, order => order.Cancel(), ct);

    // Сховище віддає копію, тож зміна стану тут не зачіпає інших запитів до UpdateAsync.
    private static async Task<Results<Ok<OrderResponse>, ProblemHttpResult>> ChangeStateAsync(
        string id, IAsyncOrderStore store, Action<Order> transition, CancellationToken ct)
    {
        if (await store.GetByIdAsync(id, ct) is not { } order)
            return NotFoundProblem(id);

        transition(order);   // недопустимий перехід → DomainException → 409 (DomainExceptionHandler)
        await store.UpdateAsync(order, ct);
        return TypedResults.Ok(order.ToResponse());
    }

    /// <summary>
    /// 404 у тому самому форматі ProblemDetails, що й 400/409/500 (лабораторна 13, завдання 2.2):
    /// раніше тут був порожній NotFound(), і тіло дописував UseStatusCodePages без detail —
    /// клієнт не знав, ЯКОГО запису немає. Номер у detail — не внутрішня деталь: його надіслав сам клієнт.
    /// </summary>
    private static ProblemHttpResult NotFoundProblem(string id) => TypedResults.Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Замовлення не знайдено.",
        detail: $"Немає замовлення з номером {id}.");

    // 4 випадкові байти → 8 шістнадцяткових цифр: короткий id для адреси, без вгадуваної послідовності.
    private static string NewId() => $"O-{Convert.ToHexString(RandomNumberGenerator.GetBytes(4))}";

    // .WithOpenApi() у .NET 10 застарілий (ASPDEPR002) — опис операції доповнюють трансформери.
    private static Task DescribeQueryParameters(
        OpenApiOperation operation, Microsoft.AspNetCore.OpenApi.OpenApiOperationTransformerContext _, CancellationToken __)
    {
        foreach (OpenApiParameter parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.Name is { } name &&
                ListOrdersQuery.Descriptions.TryGetValue(name, out string? description))
                parameter.Description = description;
        }

        return Task.CompletedTask;
    }

    private static Func<OpenApiOperation, Microsoft.AspNetCore.OpenApi.OpenApiOperationTransformerContext, CancellationToken, Task>
        DescribeConflict(string reason) => (operation, _, _) =>
        {
            if (operation.Responses?.TryGetValue("409", out IOpenApiResponse? response) == true &&
                response is OpenApiResponse conflict)
                conflict.Description = $"Conflict: {reason}.";
            return Task.CompletedTask;
        };
}
