using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Persistence;

/// <summary>
/// Одиниця роботи EF Core над базою замовлень (лабораторна 11). Контекст відстежує завантажені
/// рядки і під час SaveChanges перетворює зміни на INSERT / UPDATE / DELETE в одній транзакції.
/// Не потокобезпечний: в Api реєструється як Scoped — окремий екземпляр на кожен HTTP-запит.
/// Схему описує Fluent API нижче; змінюють її лише міграції з каталогу Migrations (у git).
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<OrderRow> Orders => Set<OrderRow>();
    public DbSet<OrderLineRow> OrderLines => Set<OrderLineRow>();

    // Підключається тут, а не в Program.cs, щоб однаково працювало в Api, у тестах і в dotnet ef.
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.AddInterceptors(SqliteUnicodeFunctions.Instance);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var order = modelBuilder.Entity<OrderRow>();
        order.ToTable("Orders");
        order.HasKey(o => o.Id);                                    // string-ключ: "O-1A2B3C4D"
        order.Property(o => o.Id).HasMaxLength(32);
        order.Property(o => o.CustomerId).IsRequired().HasMaxLength(50);
        order.Property(o => o.CreatedOn).IsRequired();
        order.Property(o => o.Status).IsRequired().HasConversion<string>().HasMaxLength(16);

        // 1:N — одне замовлення має багато рядків, рядок належить рівно одному замовленню.
        // Cascade: DELETE замовлення видаляє і його рядки (ON DELETE CASCADE у схемі SQLite).
        order.HasMany(o => o.Lines)
            .WithOne(l => l.Order)
            .HasForeignKey(l => l.OrderId)
            .IsRequired()
            .OnDelete(DeleteBehavior.Cascade);

        var line = modelBuilder.Entity<OrderLineRow>();
        line.ToTable("OrderLines", table =>
            table.HasCheckConstraint("CK_OrderLines_Quantity", "\"Quantity\" > 0"));
        line.HasKey(l => l.Id);
        line.Property(l => l.OrderId).IsRequired().HasMaxLength(32);
        line.Property(l => l.LineNo).IsRequired();
        line.Property(l => l.ProductId).IsRequired().HasMaxLength(32);
        line.Property(l => l.ProductName).IsRequired().HasMaxLength(200);
        line.Property(l => l.UnitPrice).IsRequired().HasPrecision(18, 2);
        line.Property(l => l.Quantity).IsRequired();

        // Унікальний індекс: у межах замовлення номер рядка не повторюється.
        // Він же служить індексом зовнішнього ключа OrderId (OrderId — перший стовпець).
        line.HasIndex(l => new { l.OrderId, l.LineNo }).IsUnique();
    }
}
