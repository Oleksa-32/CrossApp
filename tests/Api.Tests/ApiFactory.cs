using Core.Abstractions;
using Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Api.Tests;

/// <summary>
/// Api в пам'яті процесу тестів: справжні Program.cs, маршрути, фільтри, обробники винятків і
/// (з лабораторної 11) справжнє сховище EfOrderStore над SQLite. Кожен екземпляр фабрики має власний
/// тимчасовий файл БД, тому тести не залежать один від одного, а src/Api/data/app.db не чіпають.
/// Схему створюють ті самі міграції, що й у Development (Database.Migrate у Program.cs).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public string DatabasePath { get; } =
        Path.Combine(Path.GetTempPath(), $"crossapp-api-tests-{Guid.NewGuid():N}.db");

    /// <summary>Підміна сховища для окремого тесту (наприклад, такого, що завжди падає);
    /// null — звичайний EfOrderStore. Задавати до першого запиту.</summary>
    public IAsyncOrderStore? Store { get; set; }

    /// <summary>Підміна годинника (лабораторна 12): часовий пояс сервера для перевірки дат. Задавати до першого запиту.</summary>
    public TimeProvider? Clock { get; set; }

    /// <summary>Підміна конфігурації до старту хоста, наприклад Cors:WebOrigin. Задавати до першого запиту.</summary>
    public Dictionary<string, string?> Settings { get; } = [];

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:AppDb", $"Data Source={DatabasePath}");
        foreach ((string key, string? value) in Settings)
            builder.UseSetting(key, value);
        // Реєстрацію з Program.cs замінюємо тестовою — саме тому сховище береться з DI, а не статично.
        builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Scoped<IAsyncOrderStore>(provider =>
                Store ?? ActivatorUtilities.CreateInstance<EfOrderStore>(provider)));
            if (Clock is not null)
                services.Replace(ServiceDescriptor.Singleton(Clock));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        // Пул з'єднань Microsoft.Data.Sqlite тримає файл відкритим — спершу звільнити, потім видалити.
        SqliteConnection.ClearAllPools();
        foreach (string suffix in new[] { "", "-wal", "-shm" })
            File.Delete(DatabasePath + suffix);
    }
}
