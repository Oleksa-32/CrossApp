using Core.Abstractions;
using Core.Domain;
using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Tests;

/// <summary>
/// Інтеграційні тести сховища на справжній SQLite (лабораторна 11). Кожен тест — власний тимчасовий
/// файл БД, схема — ті самі міграції, що й у dotnet ef database update. Кожна операція йде через
/// НОВИЙ DbContext, як окремий HTTP-запит у Api: так перевіряється саме база, а не кеш контексту.
/// </summary>
public sealed class EfOrderStoreTests : IDisposable
{
    private static readonly DateTime CreatedOn = new(2026, 11, 20, 10, 30, 0);
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crossapp-infra-tests-{Guid.NewGuid():N}.db");

    public EfOrderStoreTests()
    {
        using AppDbContext db = NewContext();
        db.Database.Migrate();
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (string suffix in new[] { "", "-wal", "-shm" })
            File.Delete(_path + suffix);
    }

    private AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={_path}").Options);

    // Виконати дію над сховищем у власному контексті — «один запит».
    private async Task<T> WithStoreAsync<T>(Func<EfOrderStore, Task<T>> action)
    {
        await using AppDbContext db = NewContext();
        return await action(new EfOrderStore(db));
    }

    private Task<bool> WithStoreAsync(Func<EfOrderStore, Task> action) =>
        WithStoreAsync(async store => { await action(store); return true; });

    private static Order SampleOrder(string id = "O-0001", string customer = "C-001")
    {
        Order order = Order.Create(id, customer, CreatedOn);
        order.AddLine("P-001", "Ноутбук Lenovo", 24999m, 1);
        order.AddLine("P-002", "Мишка бездротова", 450.50m, 2);
        return order;
    }

    [Fact]
    public void Migrations_CreateBothTables_History_AndMatchTheModel()
    {
        using AppDbContext db = NewContext();

        List<string> tables = db.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table'")
            .ToList();

        Assert.Contains("Orders", tables);
        Assert.Contains("OrderLines", tables);
        Assert.Contains("__EFMigrationsHistory", tables);
        Assert.Equal(["InitialCreate"], db.Database.GetAppliedMigrations().Select(m => m[15..]));
        // Модель і знімок міграцій збігаються: хтось змінив Fluent API і забув migrations add — тест червоний.
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Add_ThenGetInNewContext_RestoresOrderWithLinesInOrder()
    {
        await WithStoreAsync(store => store.AddAsync(SampleOrder()));

        Order? loaded = await WithStoreAsync(store => store.GetByIdAsync("o-0001"));   // регістр не важливий

        Assert.NotNull(loaded);
        Assert.Equal(("O-0001", "C-001", CreatedOn, OrderStatus.Draft),
            (loaded.Id, loaded.CustomerId, loaded.CreatedOn, loaded.Status));
        Assert.Equal(["P-001", "P-002"], loaded.Lines.Select(line => line.ProductId));
        Assert.Equal(25900m, loaded.Total);
    }

    [Fact]
    public async Task Status_IsStoredAsText_AndRestoredThroughDomainTransitions()
    {
        Order order = SampleOrder();
        order.Confirm();
        await WithStoreAsync(store => store.AddAsync(order));

        Order loaded = (await WithStoreAsync(store => store.GetByIdAsync(order.Id)))!;
        await using AppDbContext db = NewContext();
        string stored = db.Database.SqlQueryRaw<string>("SELECT Status AS Value FROM Orders").Single();

        Assert.Equal(OrderStatus.Confirmed, loaded.Status);
        Assert.Equal("Confirmed", stored);
        Assert.Throws<Core.DomainException>(() => loaded.AddLine("P-9", "Що завгодно", 1m, 1));
    }

    [Fact]
    public async Task Add_DuplicateId_ThrowsDuplicateOrder_WithUniqueViolationInside()
    {
        await WithStoreAsync(store => store.AddAsync(SampleOrder()));

        // Лабораторна 13: замість InvalidOperationException — доменний виняток з Core; причина з EF лишається всередині.
        var ex = await Assert.ThrowsAsync<Core.DuplicateOrderException>(() =>
            WithStoreAsync(store => store.AddAsync(SampleOrder())));

        Assert.Equal("O-0001", ex.OrderId);
        Assert.IsType<DbUpdateException>(ex.InnerException);
    }

    [Fact]
    public async Task Update_ReplacesFieldsAndLines_InsertsAndDeletesChildRows()
    {
        await WithStoreAsync(store => store.AddAsync(SampleOrder()));

        Order existing = (await WithStoreAsync(store => store.GetByIdAsync("O-0001")))!;
        Order fewer = existing.Revise("C-002", CreatedOn, [new("P-003", "Монітор", 7000m, 3)]);
        await WithStoreAsync(store => store.UpdateAsync(fewer));

        Order afterFewer = (await WithStoreAsync(store => store.GetByIdAsync("O-0001")))!;
        Assert.Equal("C-002", afterFewer.CustomerId);
        Assert.Equal([("P-003", 3)], afterFewer.Lines.Select(line => (line.ProductId, line.Quantity)));

        Order more = afterFewer.Revise("C-002", CreatedOn,
            [new("P-003", "Монітор", 7000m, 1), new("P-004", "Кабель HDMI", 300m, 2), new("P-005", "Килимок", 150m, 1)]);
        await WithStoreAsync(store => store.UpdateAsync(more));

        Order afterMore = (await WithStoreAsync(store => store.GetByIdAsync("O-0001")))!;
        Assert.Equal(["P-003", "P-004", "P-005"], afterMore.Lines.Select(line => line.ProductId));
        await using AppDbContext db = NewContext();
        Assert.Equal(3, db.OrderLines.Count());
    }

    [Fact]
    public async Task Update_UnknownId_ThrowsInvalidOperation()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            WithStoreAsync(store => store.UpdateAsync(SampleOrder("O-404"))));
    }

    [Fact]
    public async Task Remove_DeletesOrder_AndCascadesToLines()
    {
        await WithStoreAsync(store => store.AddAsync(SampleOrder("O-0001")));
        await WithStoreAsync(store => store.AddAsync(SampleOrder("O-0002")));

        Assert.True(await WithStoreAsync(store => store.RemoveAsync("O-0001")));
        Assert.False(await WithStoreAsync(store => store.RemoveAsync("O-0001")));

        await using AppDbContext db = NewContext();
        Assert.Equal(["O-0002"], db.Orders.Select(order => order.Id));
        Assert.All(db.OrderLines, line => Assert.Equal("O-0002", line.OrderId));
    }

    [Fact]
    public async Task Query_SearchIsCaseInsensitiveForCyrillic_PagesAreStable()
    {
        for (int i = 1; i <= 5; i++)
            await WithStoreAsync(store => store.AddAsync(SampleOrder($"O-000{i}", i % 2 == 0 ? "C-EVEN" : "C-ODD")));
        Order other = Order.Create("O-0009", "C-OTHER", CreatedOn);
        other.AddLine("P-777", "Стілець", 1500m, 1);
        await WithStoreAsync(store => store.AddAsync(other));

        PagedResult<Order> byProduct = await WithStoreAsync(store => store.QueryAsync(new OrderPageQuery(1, 10, "мИшКа")));
        PagedResult<Order> page2 = await WithStoreAsync(store => store.QueryAsync(new OrderPageQuery(2, 2, "c-odd")));

        Assert.Equal(5, byProduct.Total);
        Assert.DoesNotContain(byProduct.Items, order => order.Id == "O-0009");
        Assert.Equal(3, page2.Total);
        // Однакова дата → сортування за id: O-0001, O-0003 | O-0005.
        Assert.Equal(["O-0005"], page2.Items.Select(order => order.Id));
    }

    [Fact]   // лабораторна 12: ORDER BY по сумі рядків — підзапит SUM у SQL, decimal у SQLite як REAL
    public async Task Query_SortsByTotalAndCustomer_InDatabase()
    {
        foreach ((string id, string customer, decimal price, int quantity) in new[]
                 { ("O-0001", "C-200", 450.50m, 2), ("O-0002", "C-100", 24999m, 1), ("O-0003", "C-300", 12m, 10) })
        {
            Order order = Order.Create(id, customer, CreatedOn);
            order.AddLine("P-001", "Товар", price, quantity);
            await WithStoreAsync(store => store.AddAsync(order));
        }

        PagedResult<Order> cheapFirst = await WithStoreAsync(store =>
            store.QueryAsync(new OrderPageQuery(Sort: new OrderSort(OrderSortField.Total, Descending: false))));
        PagedResult<Order> expensiveFirst = await WithStoreAsync(store =>
            store.QueryAsync(new OrderPageQuery(PageSize: 2, Sort: new OrderSort(OrderSortField.Total))));
        PagedResult<Order> byCustomer = await WithStoreAsync(store =>
            store.QueryAsync(new OrderPageQuery(Sort: new OrderSort(OrderSortField.Customer, Descending: false))));

        Assert.Equal(["O-0003", "O-0001", "O-0002"], cheapFirst.Items.Select(order => order.Id));
        // Сторінка відсортована по всій таблиці: дві найдорожчі з трьох, а не перші дві за вставкою.
        Assert.Equal(["O-0002", "O-0001"], expensiveFirst.Items.Select(order => order.Id));
        Assert.Equal(["C-100", "C-200", "C-300"], byCustomer.Items.Select(order => order.CustomerId));
    }
}
