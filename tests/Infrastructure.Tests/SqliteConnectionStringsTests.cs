using Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace Infrastructure.Tests;

/// <summary>Шлях до файлу БД: відносний — від ContentRootPath, каталог створюється (завдання 4).</summary>
public sealed class SqliteConnectionStringsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"crossapp-root-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void RelativePath_IsResolvedFromContentRoot_AndDirectoryIsCreated()
    {
        string resolved = SqliteConnectionStrings.Resolve("Data Source=data/app.db", _root);

        string dataSource = new SqliteConnectionStringBuilder(resolved).DataSource;
        Assert.Equal(Path.Combine(_root, "data", "app.db"), dataSource);
        Assert.True(Directory.Exists(Path.Combine(_root, "data")));
    }

    [Fact]
    public void MissingConnectionString_FallsBackToDefault()
    {
        string resolved = SqliteConnectionStrings.Resolve(null, _root);

        Assert.EndsWith(Path.Combine("data", "app.db"), new SqliteConnectionStringBuilder(resolved).DataSource);
    }

    [Fact]
    public void InMemoryDatabase_IsLeftAsIs()
    {
        Assert.Equal("Data Source=:memory:", SqliteConnectionStrings.Resolve("Data Source=:memory:", _root));
        Assert.False(Directory.Exists(_root));
    }
}
