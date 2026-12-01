using CrossApp.Contracts;
using Microsoft.AspNetCore.WebUtilities;

namespace Web.Services;

/// <summary>
/// Параметри списку, які сторінка передає в Api (додаткове завдання 2): пошук, сортування і сторінку
/// виконує сервер у SQL, а UI лише складає рядок запиту. Назви параметрів — зі спільного контракту.
/// </summary>
public sealed record OrderListQuery(int Page = 1, int PageSize = 10, string? Search = null, string? Sort = null)
{
    /// <summary>api/v1/orders?page=1&amp;pageSize=10&amp;search=…&amp;sort=-total — відносно BaseAddress.</summary>
    public string ToRelativeUrl()
    {
        var parameters = new Dictionary<string, string?>
        {
            [OrderQuery.Page] = Page.ToString(System.Globalization.CultureInfo.InvariantCulture),
            [OrderQuery.PageSize] = PageSize.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        if (!string.IsNullOrWhiteSpace(Search))
            parameters[OrderQuery.Search] = Search.Trim();
        if (!string.IsNullOrWhiteSpace(Sort))
            parameters[OrderQuery.Sort] = Sort;

        // QueryHelpers кодує значення (кирилиця, пробіли, &), тож пошук "ноутбук & мишка" не зламає URL.
        return QueryHelpers.AddQueryString(OrderQuery.Route, parameters);
    }
}
