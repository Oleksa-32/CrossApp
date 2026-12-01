using Core;
using Core.Abstractions;
using Core.Domain;
using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure;

/// <summary>
/// Сховище замовлень на EF Core + SQLite (лабораторна 11). Реалізує той самий
/// <see cref="IAsyncOrderStore"/> з Core, що й сховище в пам'яті тижня 10, тому маршрути, DTO і
/// JSON Api не змінилися — змінилася лише реєстрація в DI. Читання — AsNoTracking (лише показати),
/// запис — через відстежувані рядки і SaveChangesAsync. Назовні виходять тільки доменні Order,
/// відновлені через Order.Create / AddLine / Confirm / Cancel, — з тими самими інваріантами.
/// </summary>
public sealed class EfOrderStore(AppDbContext db) : IAsyncOrderStore
{
    public async Task<PagedResult<Order>> QueryAsync(OrderPageQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.Page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(query.PageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(query.PageSize, OrderPageQuery.MaxPageSize);

        // IQueryable: фільтр, підрахунок, сортування і Skip/Take EF перетворить на SQL —
        // з бази прийде лише одна сторінка, а не вся таблиця.
        IQueryable<OrderRow> rows = db.Orders.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            string term = query.Search.Trim().ToUpperInvariant();
            // Це не виклик .NET, а вираз для SQL: EF перекладає ToUpper() в upper() SQLite (з Unicode —
            // SqliteUnicodeFunctions). Перевантаження з CultureInfo / StringComparison, яких просять
            // CA1304/CA1311/CA1862, у SQL не перекладаються — запит упав би під час виконання.
#pragma warning disable CA1304, CA1311, CA1862
            rows = rows.Where(order =>
                order.Id.ToUpper().Contains(term) ||
                order.CustomerId.ToUpper().Contains(term) ||
                order.Lines.Any(line => line.ProductName.ToUpper().Contains(term)));
#pragma warning restore CA1304, CA1311, CA1862
        }

        int total = await rows.CountAsync(ct);
        List<OrderRow> page = await ApplySort(rows, query.EffectiveSort)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Include(order => order.Lines.OrderBy(line => line.LineNo))
            .ToListAsync(ct);

        // Далі — вже в пам'яті (LINQ to Objects): Order.Create у SQL не перекладається.
        return new PagedResult<Order>(page.Select(ToDomain).ToList(), total, query.Page, query.PageSize);
    }

    /// <summary>
    /// Сортування на боці БД (лабораторна 12, додаткове завдання 2) — ORDER BY у тому ж SELECT, що й
    /// LIMIT/OFFSET, тож сторінка відсортована по всій таблиці, а не лише в межах завантажених рядків.
    /// Сума замовлення в таблиці не зберігається: це підзапит SUM(UnitPrice * Quantity) по OrderLines.
    /// SQLite не вміє ORDER BY для decimal (EF зберігає його як TEXT), тому сума рахується в REAL —
    /// для порядку записів точності double досить, а показується користувачу точна сума з домену.
    /// </summary>
    private static IOrderedQueryable<OrderRow> ApplySort(IQueryable<OrderRow> rows, OrderSort sort)
    {
        IOrderedQueryable<OrderRow> ordered = (sort.Field, sort.Descending) switch
        {
            (OrderSortField.Id, false) => rows.OrderBy(order => order.Id),
            (OrderSortField.Id, true) => rows.OrderByDescending(order => order.Id),
            (OrderSortField.Customer, false) => rows.OrderBy(order => order.CustomerId),
            (OrderSortField.Customer, true) => rows.OrderByDescending(order => order.CustomerId),
            (OrderSortField.Total, false) => rows.OrderBy(order =>
                order.Lines.Sum(line => (double)line.UnitPrice * line.Quantity)),
            (OrderSortField.Total, true) => rows.OrderByDescending(order =>
                order.Lines.Sum(line => (double)line.UnitPrice * line.Quantity)),
            (_, false) => rows.OrderBy(order => order.CreatedOn),
            _ => rows.OrderByDescending(order => order.CreatedOn)
        };

        // Другий ключ — номер: однакові дати, клієнти чи суми не перескакують між сторінками.
        return sort.Field == OrderSortField.Id ? ordered : ordered.ThenBy(order => order.Id);
    }

    public async Task<Order?> GetByIdAsync(string id, CancellationToken ct = default)
    {
        string key = NormalizeId(id);
        OrderRow? row = await db.Orders
            .AsNoTracking()
            .Include(order => order.Lines.OrderBy(line => line.LineNo))
            .SingleOrDefaultAsync(order => order.Id == key, ct);

        return row is null ? null : ToDomain(row);
    }

    public async Task AddAsync(Order item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        OrderRow row = ToRow(item);
        db.Orders.Add(row);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Контракт IAsyncOrderStore: дубль id — доменний DuplicateOrderException, а не помилка SQLite.
            // Код SQLite розпізнається тут, в Infrastructure, — Api про SqliteException не знає (лаб. 13).
            db.Entry(row).State = EntityState.Detached;
            throw new DuplicateOrderException(item.Id, ex);
        }
    }

    public async Task UpdateAsync(Order item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        // Без AsNoTracking: контекст має бачити, які саме поля змінилися.
        OrderRow row = await db.Orders
            .Include(order => order.Lines)
            .SingleOrDefaultAsync(order => order.Id == item.Id, ct)
            ?? throw new InvalidOperationException($"Немає замовлення з id={item.Id}, оновлювати нічого.");

        row.CustomerId = item.CustomerId;
        row.CreatedOn = item.CreatedOn;
        row.Status = item.Status;
        SyncLines(row, item.Lines);

        await db.SaveChangesAsync(ct);   // UPDATE / INSERT / DELETE — однією транзакцією
    }

    public async Task<bool> RemoveAsync(string id, CancellationToken ct = default)
    {
        string key = NormalizeId(id);
        OrderRow? row = await db.Orders.SingleOrDefaultAsync(order => order.Id == key, ct);
        if (row is null)
            return false;

        // Рядки не завантажуються: їх видалить сама SQLite за ON DELETE CASCADE.
        db.Orders.Remove(row);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public override string ToString() =>
        $"{nameof(EfOrderStore)} (SQLite: {db.Database.GetDbConnection().DataSource})";

    // ---- Мапінг Row ↔ Order -------------------------------------------------------------

    /// <summary>
    /// Row → домен лише через публічні фабрики: Create перевіряє id, клієнта і дату, AddLine —
    /// кожен рядок, Confirm — що замовлення не порожнє. Зіпсований рядок у БД дасть виняток,
    /// а не невалідний Order. Приватний конструктор і рефлексія не використовуються.
    /// </summary>
    private static Order ToDomain(OrderRow row)
    {
        Order order = Order.Create(row.Id, row.CustomerId, row.CreatedOn);
        foreach (OrderLineRow line in row.Lines.OrderBy(line => line.LineNo))
            order.AddLine(line.ProductId, line.ProductName, line.UnitPrice, line.Quantity);

        switch (row.Status)
        {
            case OrderStatus.Confirmed:
                order.Confirm();
                break;
            case OrderStatus.Cancelled:
                order.Cancel();
                break;
        }

        return order;
    }

    private static OrderRow ToRow(Order order) => new()
    {
        Id = order.Id,
        CustomerId = order.CustomerId,
        CreatedOn = order.CreatedOn,
        Status = order.Status,
        Lines = order.Lines.Select((line, index) => ToRow(line, index + 1)).ToList()
    };

    private static OrderLineRow ToRow(OrderLine line, int lineNo) => new()
    {
        LineNo = lineNo,
        ProductId = line.ProductId,
        ProductName = line.ProductName,
        UnitPrice = line.UnitPrice,
        Quantity = line.Quantity
    };

    /// <summary>
    /// Рядки зіставляються за номером: наявні оновлюються на місці, нові додаються, зайві
    /// видаляються. Так номер рядка ніколи не повторюється навіть посеред SaveChanges
    /// (унікальний індекс OrderId + LineNo), а незмінені рядки не дають зайвих UPDATE.
    /// </summary>
    private void SyncLines(OrderRow row, IReadOnlyList<OrderLine> lines)
    {
        List<OrderLineRow> current = row.Lines.OrderBy(line => line.LineNo).ToList();

        for (int i = 0; i < lines.Count; i++)
        {
            if (i >= current.Count)
            {
                row.Lines.Add(ToRow(lines[i], i + 1));
                continue;
            }

            OrderLineRow target = current[i];
            target.ProductId = lines[i].ProductId;
            target.ProductName = lines[i].ProductName;
            target.UnitPrice = lines[i].UnitPrice;
            target.Quantity = lines[i].Quantity;
        }

        foreach (OrderLineRow extra in current.Skip(lines.Count))
            db.OrderLines.Remove(extra);
    }

    // Домен зберігає номери у верхньому регістрі, а SQL-порівняння «=» чутливе до регістру:
    // /api/v1/orders/o-1a2b3c4d має знаходити те саме, що й у сховищі в пам'яті тижня 10.
    private static string NormalizeId(string id) =>
        string.IsNullOrWhiteSpace(id) ? "" : id.Trim().ToUpperInvariant();

    // SQLITE_CONSTRAINT (19): PRIMARY KEY (1555) або UNIQUE (2067).
    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqliteException { SqliteErrorCode: 19, SqliteExtendedErrorCode: 1555 or 2067 };
}
