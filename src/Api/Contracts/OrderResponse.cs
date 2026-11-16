using Core.Abstractions;
using Core.Domain;

namespace Api.Contracts;

/// <summary>
/// Вихідний DTO — HTTP-контракт замовлення, який бачать curl, Scalar і (з тижня 12) Blazor.
/// Він навмисно відокремлений і від сутності <see cref="Order"/> (приватні сетери, методи,
/// інваріанти), і від Core.Dto.OrderDto (формат файлу сховища): кожен з трьох може змінюватися
/// незалежно, а назви полів JSON тут зафіксовано для клієнтів.
/// </summary>
/// <param name="Id">Номер замовлення, наприклад "O-1A2B3C4D".</param>
/// <param name="Customer">Ідентифікатор клієнта, наприклад "C-001".</param>
/// <param name="CreatedAt">Момент створення замовлення.</param>
/// <param name="Status">Стан рядком: Draft, Confirmed або Cancelled.</param>
/// <param name="Lines">Рядки замовлення.</param>
/// <param name="Total">Сума замовлення — обчислює домен, клієнт її не передає.</param>
public sealed record OrderResponse(
    string Id,
    string Customer,
    DateTime CreatedAt,
    string Status,
    IReadOnlyList<OrderLineResponse> Lines,
    decimal Total);

/// <summary>Рядок замовлення у відповіді Api.</summary>
public sealed record OrderLineResponse(
    string ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity,
    decimal LineTotal);

/// <summary>Відповідь GET /api/orders/{id}/total (маршрут варіанта «Замовлення»).</summary>
/// <param name="Currency">Валюта з конфігурації Orders:Currency (лабораторна 9).</param>
public sealed record OrderTotalResponse(string Id, int LinesCount, decimal Total, string Currency);

/// <summary>Сторінка списку (додаткове завдання 1): { items, total, page, pageSize }.</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

/// <summary>Єдине місце мапінгу домену в HTTP-контракт.</summary>
public static class OrderMapping
{
    public static OrderResponse ToResponse(this Order order) => new(
        order.Id,
        order.CustomerId,
        order.CreatedOn,
        order.Status.ToString(),
        order.Lines
            .Select(line => new OrderLineResponse(
                line.ProductId, line.ProductName, line.UnitPrice, line.Quantity, line.LineTotal))
            .ToList(),
        order.Total);

    public static PagedResponse<OrderResponse> ToResponse(this PagedResult<Order> page) =>
        new(page.Items.Select(order => order.ToResponse()).ToList(), page.Total, page.Page, page.PageSize);
}
