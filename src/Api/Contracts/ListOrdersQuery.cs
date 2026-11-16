using Core.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace Api.Contracts;

/// <summary>
/// Параметри рядка запиту GET /api/orders?page=1&amp;pageSize=20&amp;search=... (додаткове завдання 1).
/// Обробник отримує їх одним об'єктом через [AsParameters]; межі значень перевіряє
/// ListOrdersQueryValidator, тому page=0 дає 400 з переліком полів, а не порожню сторінку.
/// Описи параметрів для OpenAPI додає операційний трансформер у OrderEndpoints:
/// [Description] на параметрах конструктора тут ламає генерацію документа (InvalidCastException
/// в Microsoft.AspNetCore.OpenApi 10.0.15).
/// </summary>
// [FromQuery(Name = …)] — імена в документі OpenAPI як у JSON (camelCase); прив'язка й так нечутлива до регістру.
public sealed record ListOrdersQuery(
    [FromQuery(Name = "page")] int Page = 1,
    [FromQuery(Name = "pageSize")] int PageSize = 20,
    [FromQuery(Name = "search")] string? Search = null)
{
    public static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["page"] = "Номер сторінки, починаючи з 1.",
        ["pageSize"] = $"Записів на сторінці: від 1 до {OrderPageQuery.MaxPageSize}.",
        ["search"] = "Підрядок у номері замовлення, клієнті або назві товару."
    };

    public OrderPageQuery ToQuery() => new(Page, PageSize, Search);
}
