using Core.Domain;

namespace Core.Abstractions;

/// <summary>
/// Умова вибірки сторінки замовлень (лабораторна 10, додаткове завдання 1). Межі значень
/// перевіряє Api до виклику сховища; тут — лише сам запит, однаковий для будь-якого сховища.
/// </summary>
/// <param name="Page">Номер сторінки, починаючи з 1.</param>
/// <param name="PageSize">Кількість записів на сторінці.</param>
/// <param name="Search">Підрядок у номері замовлення, клієнті чи назві товару (без урахування регістру).</param>
public sealed record OrderPageQuery(int Page = 1, int PageSize = 20, string? Search = null)
{
    public const int MaxPageSize = 100;

    /// <summary>
    /// Фільтр → стабільне сортування (новіші спершу, за рівної дати — за номером) → Skip/Take.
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
            string term = Search.Trim().ToUpperInvariant();
            filtered = filtered.Where(order =>
                order.Id.ToUpper().Contains(term) ||
                order.CustomerId.ToUpper().Contains(term) ||
                order.Lines.Any(line => line.ProductName.ToUpper().Contains(term)));
        }

        int total = filtered.Count();
        List<Order> items = filtered
            .OrderByDescending(order => order.CreatedOn)
            .ThenBy(order => order.Id)
            .Skip((Page - 1) * PageSize)
            .Take(PageSize)
            .ToList();

        return new PagedResult<Order>(items, total, Page, PageSize);
    }
}

/// <summary>Сторінка результатів і загальна кількість записів, що задовольняють умову.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
