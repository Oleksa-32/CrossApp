using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Infrastructure.Persistence;

/// <summary>
/// Вбудована в SQLite функція upper() змінює регістр лише латиниці: upper('Ноутбук') = 'Ноутбук'.
/// Пошук у сховищі в пам'яті (тиждень 10) не залежав від регістру і для кирилиці, тож тут upper
/// замінюється на .NET-версію при кожному відкритті з'єднання. EF Core перекладає string.ToUpper()
/// у виклик upper(...) у SQL, тому LINQ-запит у EfOrderStore лишається звичайним LINQ.
/// </summary>
public sealed class SqliteUnicodeFunctions : DbConnectionInterceptor
{
    public static readonly SqliteUnicodeFunctions Instance = new();

    private SqliteUnicodeFunctions() { }

    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) =>
        Register(connection);

    public override Task ConnectionOpenedAsync(
        DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Register(connection);
        return Task.CompletedTask;
    }

    private static void Register(DbConnection connection)
    {
        if (connection is SqliteConnection sqlite)
            sqlite.CreateFunction("upper", (string? value) => value?.ToUpperInvariant(), isDeterministic: true);
    }
}
