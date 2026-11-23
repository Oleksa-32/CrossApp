using Core.Domain;

namespace Infrastructure.Persistence;

/// <summary>
/// Модель зберігання замовлення — рядок таблиці Orders (лабораторна 11). Це НЕ доменна сутність:
/// публічні сетери, порожній конструктор і навігація Lines потрібні EF Core, щоб матеріалізувати
/// рядок і відстежувати зміни. Доменний <see cref="Order"/> лишається без змін і без навігацій;
/// перетворення в обидва боки робить EfOrderStore, у домен — лише через Order.Create і AddLine.
/// </summary>
public sealed class OrderRow
{
    public string Id { get; set; } = "";
    public string CustomerId { get; set; } = "";
    public DateTime CreatedOn { get; set; }

    /// <summary>Зберігається рядком (Draft / Confirmed / Cancelled), а не числом: так його видно в
    /// клієнті SQLite, і перестановка членів enum не зіпсує вже збережені дані.</summary>
    public OrderStatus Status { get; set; }

    /// <summary>Сторона «багато» зв'язку 1:N. Сума замовлення тут не зберігається — її рахує домен з рядків.</summary>
    public List<OrderLineRow> Lines { get; set; } = [];
}

/// <summary>
/// Рядок замовлення — таблиця OrderLines. Зовнішній ключ OrderId посилається на Orders.Id;
/// видалення замовлення каскадно видаляє його рядки (DeleteBehavior.Cascade в AppDbContext).
/// </summary>
public sealed class OrderLineRow
{
    /// <summary>Сурогатний ключ: SQLite призначає його сам (INTEGER PRIMARY KEY AUTOINCREMENT).</summary>
    public int Id { get; set; }

    public string OrderId { get; set; } = "";

    /// <summary>Порядковий номер рядка в замовленні (1, 2, …). Реляційна таблиця не має власного
    /// порядку, тож без нього рядки могли б повернутися у відповідь Api переставленими.</summary>
    public int LineNo { get; set; }

    public string ProductId { get; set; } = "";
    public string ProductName { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }

    /// <summary>Сторона «один»: замовлення, якому належить рядок.</summary>
    public OrderRow Order { get; set; } = null!;
}
