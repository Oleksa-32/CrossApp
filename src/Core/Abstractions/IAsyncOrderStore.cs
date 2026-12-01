using Core.Domain;

namespace Core.Abstractions;

/// <summary>
/// Асинхронний контракт сховища замовлень (лабораторна 10). Його бачать обробники маршрутів
/// Api: кожен метод приймає CancellationToken, тож розірване клієнтом з'єднання
/// (HttpContext.RequestAborted) зупиняє і роботу зі сховищем. На тижні 11 цей самий контракт
/// реалізує EF Core (ToListAsync / SaveChangesAsync) — маршрути й формат відповідей Api
/// при цьому не зміняться. Синхронний <see cref="IOrderStore"/> лишається для Cli.
/// </summary>
public interface IAsyncOrderStore
{
    /// <summary>Сторінка замовлень за умовою пошуку разом із загальною кількістю збігів.</summary>
    Task<PagedResult<Order>> QueryAsync(OrderPageQuery query, CancellationToken ct = default);

    /// <summary>Замовлення разом із рядками або null, якщо такого id немає.</summary>
    Task<Order?> GetByIdAsync(string id, CancellationToken ct = default);

    /// <summary>Додає нове замовлення; дубль id — <see cref="DuplicateOrderException"/>.</summary>
    Task AddAsync(Order item, CancellationToken ct = default);

    /// <summary>Замінює збережений стан замовлення; невідомий id — InvalidOperationException.</summary>
    Task UpdateAsync(Order item, CancellationToken ct = default);

    /// <summary>true, якщо замовлення було і його видалено.</summary>
    Task<bool> RemoveAsync(string id, CancellationToken ct = default);
}
