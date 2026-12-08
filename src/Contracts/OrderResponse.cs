namespace CrossApp.Contracts;

/// <summary>
/// Вихідний DTO — HTTP-контракт замовлення, який бачать curl, Scalar і Blazor-клієнт src/Web.
/// З лабораторної 12 живе у спільному проєкті Contracts: Api серіалізує його, Web десеріалізує
/// той самий тип, тож розбіжність назв чи типів полів ловить компілятор, а не користувач.
/// Від сутності Core.Domain.Order і від формату файлу Core.Dto.OrderDto він відокремлений навмисно.
/// </summary>
/// <param name="Id">Номер замовлення, наприклад "O-1A2B3C4D".</param>
/// <param name="Customer">Ідентифікатор клієнта, наприклад "C-001".</param>
/// <param name="CreatedAt">Момент створення замовлення.</param>
/// <param name="Status">Стан рядком: Draft, Confirmed або Cancelled (<see cref="OrderStatuses"/>).</param>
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

/// <summary>Відповідь GET /api/v1/orders/{id}/total (маршрут варіанта «Замовлення»).</summary>
/// <param name="Id">Номер замовлення.</param>
/// <param name="LinesCount">Кількість рядків.</param>
/// <param name="Total">Сума замовлення, обчислена доменом.</param>
/// <param name="Currency">Валюта з конфігурації Orders:Currency (лабораторна 9).</param>
public sealed record OrderTotalResponse(string Id, int LinesCount, decimal Total, string Currency);

/// <summary>Сторінка списку: { items, total, page, pageSize }.</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

/// <summary>Значення поля <see cref="OrderResponse.Status"/> — як Core.Domain.OrderStatus.ToString().</summary>
public static class OrderStatuses
{
    public const string Draft = "Draft";
    public const string Confirmed = "Confirmed";
    public const string Cancelled = "Cancelled";
}
