namespace Core.Abstractions;

/// <summary>Поле, за яким сортується сторінка замовлень (лабораторна 12, додаткове завдання 2).</summary>
public enum OrderSortField
{
    CreatedAt,
    Id,
    Customer,
    Total
}

/// <summary>
/// Порядок сторінки: поле і напрямок. Core не знає рядкових ключів HTTP ("-total") — їх у
/// цей тип перекладає Api; так домен не залежить від формату рядка запиту.
/// </summary>
public sealed record OrderSort(OrderSortField Field = OrderSortField.CreatedAt, bool Descending = true)
{
    /// <summary>Новіші спершу — порядок, що діяв до появи сортування (лабораторна 10).</summary>
    public static readonly OrderSort Default = new();
}
