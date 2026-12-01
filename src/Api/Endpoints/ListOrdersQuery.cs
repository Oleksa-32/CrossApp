using Core.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace Api.Endpoints;

/// <summary>
/// Параметри рядка запиту GET /api/v1/orders?page=1&amp;pageSize=20&amp;search=...&amp;sort=-total
/// (лабораторна 10, додаткове завдання 1; sort — лабораторна 12, додаткове завдання 2).
/// Обробник отримує їх одним об'єктом через [AsParameters]; межі значень перевіряє
/// ListOrdersQueryValidator, тому page=0 дає 400 з переліком полів, а не порожню сторінку.
/// Описи параметрів для OpenAPI додає операційний трансформер у OrderEndpoints:
/// [Description] на параметрах конструктора тут ламає генерацію документа (InvalidCastException
/// в Microsoft.AspNetCore.OpenApi 10.0.15).
/// </summary>
// [FromQuery(Name = …)] — імена в документі OpenAPI як у JSON (camelCase); прив'язка й так нечутлива до регістру.
// Назви параметрів — константи спільного контракту CrossApp.Contracts.OrderQuery: ті самі рядки складає Web.
public sealed record ListOrdersQuery(
    [FromQuery(Name = OrderQuery.Page)] int Page = 1,
    [FromQuery(Name = OrderQuery.PageSize)] int PageSize = 20,
    [FromQuery(Name = OrderQuery.Search)] string? Search = null,
    [FromQuery(Name = OrderQuery.Sort)] string? Sort = null)
{
    public static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [OrderQuery.Page] = "Номер сторінки, починаючи з 1.",
        [OrderQuery.PageSize] = $"Записів на сторінці: від 1 до {OrderPageQuery.MaxPageSize}.",
        [OrderQuery.Search] = "Підрядок у номері замовлення, клієнті або назві товару.",
        [OrderQuery.Sort] = $"Порядок: {string.Join(", ", OrderSortKeys.All)}. Префікс «-» — за спаданням. " +
                            $"Типово {OrderSortKeys.Default} (новіші спершу)."
    };

    public OrderPageQuery ToQuery() => new(Page, PageSize, Search, ParseSort(Sort));

    /// <summary>
    /// Рядковий ключ HTTP-контракту → тип Core. Невідомий ключ сюди не доходить: його відхиляє
    /// ListOrdersQueryValidator (400), тож тут лише переклад без повторної перевірки.
    /// </summary>
    public static OrderSort ParseSort(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return OrderSort.Default;

        string trimmed = key.Trim();
        OrderSortField field = OrderSortKeys.FieldOf(trimmed).ToLowerInvariant() switch
        {
            "id" => OrderSortField.Id,
            "customer" => OrderSortField.Customer,
            "total" => OrderSortField.Total,
            _ => OrderSortField.CreatedAt
        };

        return new OrderSort(field, OrderSortKeys.IsDescending(trimmed));
    }
}
