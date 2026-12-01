using Core.Abstractions;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Infrastructure;

/// <summary>
/// Реєстрація шару Infrastructure в DI (лабораторна 13). Раніше AddDbContext, UseSqlite і Migrate
/// жили в Program.cs Api, тож Api знав про EF Core і SQLite. Тепер Api викликає один метод і бачить
/// лише абстракцію з Core — <see cref="IAsyncOrderStore"/>. Заміна SQLite на PostgreSQL змінить цей
/// файл і конфігурацію, але не Core і не обробники маршрутів.
/// </summary>
public static class DependencyInjection
{
    /// <summary>Ім'я рядка підключення: ConnectionStrings:AppDb (appsettings, змінна ConnectionStrings__AppDb).</summary>
    public const string ConnectionStringName = "AppDb";

    /// <summary>
    /// AppDbContext (Scoped — свій екземпляр на кожен запит, бо контекст не потокобезпечний) і
    /// EfOrderStore як <see cref="IAsyncOrderStore"/> (теж Scoped: Singleton зі Scoped-залежністю —
    /// captive dependency). Конфігурацію читає фабрика опцій, тобто після того, як свої джерела
    /// додали всі (зокрема WebApplicationFactory у тестах); відносний шлях — від ContentRootPath.
    /// </summary>
    public static IServiceCollection AddOrderPersistence(this IServiceCollection services)
    {
        services.AddDbContext<AppDbContext>(
            (provider, options) => options.UseSqlite(SqliteConnectionStrings.Resolve(
                provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName),
                provider.GetRequiredService<IHostEnvironment>().ContentRootPath)),
            contextLifetime: ServiceLifetime.Scoped,
            optionsLifetime: ServiceLifetime.Singleton);
        services.AddScoped<IAsyncOrderStore, EfOrderStore>();
        return services;
    }

    /// <summary>
    /// Схема БД — лише міграціями. <paramref name="applyMigrations"/> = true зручно в Development
    /// (база з'являється сама під час старту); у Production міграції — окремий крок розгортання:
    /// dotnet ef database update / migrations script / bundle.
    /// </summary>
    /// <param name="services">Кореневий провайдер застосунку.</param>
    /// <param name="applyMigrations">Чи застосувати міграції зараз.</param>
    /// <returns>Шлях до файлу БД — для запису в журнал під час старту.</returns>
    public static string InitializeOrderDatabase(this IServiceProvider services, bool applyMigrations)
    {
        using IServiceScope scope = services.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (applyMigrations)
            db.Database.Migrate();
        return db.Database.GetDbConnection().DataSource;
    }
}
