using Core.Abstractions;
using Core.Storage;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Api.Tests;

/// <summary>
/// Api в пам'яті процесу тестів: справжні Program.cs, маршрути, фільтри й обробники винятків,
/// але без мережі і без порту. Кожен екземпляр фабрики має власне порожнє сховище, тож тести
/// не залежать від демо-даних Development і один від одного.
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    /// <summary>Сховище, яке отримає Api; тест може підмінити його до першого запиту.</summary>
    public IAsyncOrderStore Store { get; set; } = new SynchronizedOrderStore(new InMemoryOrderStore());

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        // Реєстрацію з Program.cs замінюємо тестовою — саме тому сховище береться з DI, а не статично.
        builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton(_ => Store)));
    }
}
