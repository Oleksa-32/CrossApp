using Microsoft.Data.Sqlite;

namespace Infrastructure.Persistence;

/// <summary>
/// Рядок підключення SQLite з конфігурації (ConnectionStrings:AppDb) → готовий до використання.
/// Відносний шлях до файлу рахується від каталогу застосунку (ContentRootPath), а не від поточного
/// каталогу термінала: інакше dotnet run і dotnet ef, запущені з різних місць, створили б два різні
/// app.db («no such table: Orders»). Каталог для файлу створюється, бо SQLite створює лише сам файл.
/// </summary>
public static class SqliteConnectionStrings
{
    public const string Default = "Data Source=data/app.db";

    public static string Resolve(string? configured, string contentRootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRootPath);

        var builder = new SqliteConnectionStringBuilder(
            string.IsNullOrWhiteSpace(configured) ? Default : configured);

        // База в пам'яті (Data Source=:memory: або Mode=Memory) файлу не має.
        if (builder.Mode == SqliteOpenMode.Memory || builder.DataSource is "" or ":memory:")
            return builder.ToString();

        // Path.Combine + GetFullPath: роздільник і нормалізація «..» — під поточну ОС.
        string fullPath = Path.GetFullPath(Path.IsPathRooted(builder.DataSource)
            ? builder.DataSource
            : Path.Combine(contentRootPath, builder.DataSource));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        builder.DataSource = fullPath;
        return builder.ToString();
    }
}
