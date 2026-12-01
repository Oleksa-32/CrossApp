using Core.Domain;

namespace Core.Abstractions;

/// <summary>
/// Умова вибірки сторінки замовлень (лабораторна 10, додаткове завдання 1). Межі значень
/// перевіряє Api до виклику сховища; тут — лише сам запит, однаковий для будь-якого сховища.
/// </summary>
/// <param name="Page">Номер сторінки, починаючи з 1.</param>
/// <param name="PageSize">Кількість записів на сторінці.</param>
/// <param name="Search">Підрядок у номері замовлення, клієнті чи назві товару (без урахування регістру).</param>
/// <param name="Sort">Поле і напрямок сортування; null — <see cref="OrderSort.Default"/> (лабораторна 12).</param>
public sealed record OrderPageQuery(int Page = 1, int PageSize = 20, string? Search = null, OrderSort? Sort = null)
{
    public const int MaxPageSize = 100;

    /// <summary>Фактичний порядок: заданий або типовий (новіші спершу).</summary>
    public OrderSort EffectiveSort => Sort ?? OrderSort.Default;

    /// <summary>
    /// Фільтр → стабільне сортування (за обраним полем, за рівних значень — за номером) → Skip/Take.
    /// Без стабільного порядку той самий запис міг би потрапити на дві сторінки поспіль.
    /// Написано над IQueryable: сховище в пам'яті передає List().AsQueryable(), а EF Core
    /// на тижні 11 — DbSet, і той самий вираз перетвориться на SQL.
    /// </summary>
    public PagedResult<Order> Apply(IQueryable<Order> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(Page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(PageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(PageSize, MaxPageSize);

        IQueryable<Order> filtered = source;
        if (!string.IsNullOrWhiteSpace(Search))
        {
            string term = Search.Trim();
            filtered = filtered.Where(order =>
                order.Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                order.CustomerId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                order.Lines.Any(line => line.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase)));
        }

        int total = filtered.Count();
        List<Order> items = ApplySort(filtered, EffectiveSort)
            .Skip((Page - 1) * PageSize)
            .Take(PageSize)
            .ToList();

        return new PagedResult<Order>(items, total, Page, PageSize);
    }

    /// <summary>
    /// Порядок за обраним полем; другий ключ — номер замовлення, щоб за однакових дат, клієнтів чи
    /// сум записи не «перескакували» між сторінками. EfOrderStore робить те саме над OrderRow у SQL.
    /// </summary>
    private static IOrderedQueryable<Order> ApplySort(IQueryable<Order> source, OrderSort sort)
    {
        IOrderedQueryable<Order> ordered = (sort.Field, sort.Descending) switch
        {
            (OrderSortField.Id, false) => source.OrderBy(order => order.Id),
            (OrderSortField.Id, true) => source.OrderByDescending(order => order.Id),
            (OrderSortField.Customer, false) => source.OrderBy(order => order.CustomerId),
            (OrderSortField.Customer, true) => source.OrderByDescending(order => order.CustomerId),
            (OrderSortField.Total, false) => source.OrderBy(order => order.Total),
            (OrderSortField.Total, true) => source.OrderByDescending(order => order.Total),
            (_, false) => source.OrderBy(order => order.CreatedOn),
            _ => source.OrderByDescending(order => order.CreatedOn)
        };

        return sort.Field == OrderSortField.Id ? ordered : ordered.ThenBy(order => order.Id);
    }
}

/// <summary>Сторінка результатів і загальна кількість записів, що задовольняють умову.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
