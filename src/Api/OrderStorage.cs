using Core;
using Core.Abstractions;
using Core.Configuration;
using Core.Storage;

namespace Api;

/// <summary>
/// Реєстрація сховища в DI (завдання 6). Яке саме сховище — вирішує конфігурація:
/// Storage:Provider = Memory (типово) або File (FileOrderStore тижня 9, шлях — як у Cli).
/// Обидва загорнуто в SynchronizedOrderStore: Singleton обслуговує паралельні запити.
/// На тижні 11 тут з'явиться AddDbContext + AddScoped&lt;IAsyncOrderStore, EfOrderStore&gt;,
/// а маршрути не зміняться.
/// </summary>
public static class OrderStorage
{
    public static IServiceCollection AddOrderStorage(this IServiceCollection services)
    {
        // Конфігурація читається у фабриці, тобто вже після того, як свої джерела додали всі
        // (зокрема WebApplicationFactory у тестах), а не на етапі побудови builder.
        services.AddSingleton<IAsyncOrderStore>(provider =>
        {
            IConfiguration config = provider.GetRequiredService<IConfiguration>();
            IConfigurationSection section = config.GetSection("Storage");
            string kind = section["Provider"] ?? "Memory";
            bool seed = section.GetValue<bool>("Seed");

            IOrderStore inner = kind.ToUpperInvariant() switch
            {
                "MEMORY" => new InMemoryOrderStore(seed ? SampleData.Orders() : null),
                "FILE" => new FileOrderStore((section.Get<StorageOptions>() ?? new StorageOptions())
                    .ResolveFullPath(AppContext.BaseDirectory)),
                _ => throw new InvalidOperationException($"Storage:Provider '{kind}' не підтримується: очікую Memory або File.")
            };

            provider.GetRequiredService<ILogger<SynchronizedOrderStore>>()
                .LogInformation("Сховище замовлень: {Store}", inner);
            return new SynchronizedOrderStore(inner);
        });

        return services;
    }
}
