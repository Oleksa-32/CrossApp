using Core.Abstractions;
using Core.Domain;

namespace Core.Storage;

/// <summary>
/// Адаптер (лабораторна 10): робить будь-яке синхронне <see cref="IOrderStore"/> тижнів 5–9
/// (InMemoryOrderStore, FileOrderStore) асинхронним і потокобезпечним. Api реєструє сховище як
/// Singleton, тому один екземпляр одночасно обслуговує багато HTTP-запитів, а Dictionary всередині
/// внутрішніх сховищ не потокобезпечний. SemaphoreSlim(1, 1) — асинхронний аналог lock: на ньому
/// можна чекати через await і скасувати очікування токеном.
/// Сховище обмінюється з викликачем лише КОПІЯМИ замовлень (як справжня БД): обробник, що
/// змінює отриманий об'єкт, не змінює дані інших запитів в обхід UpdateAsync.
/// </summary>
public sealed class SynchronizedOrderStore(IOrderStore inner) : IAsyncOrderStore, IDisposable
{
    private readonly IOrderStore _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly SemaphoreSlim _gate = new(1, 1);

    public Task<PagedResult<Order>> QueryAsync(OrderPageQuery query, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return LockedAsync(() =>
        {
            PagedResult<Order> page = query.Apply(_inner.List().AsQueryable());
            return page with { Items = page.Items.Select(Copy).ToList() };
        }, ct);
    }

    public Task<Order?> GetByIdAsync(string id, CancellationToken ct = default) =>
        LockedAsync(() => _inner.GetById(id) is { } found ? Copy(found) : null, ct);

    public Task AddAsync(Order item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        Order copy = Copy(item);
        return LockedAsync(() => { _inner.Add(copy); return true; }, ct);
    }

    public Task UpdateAsync(Order item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        Order copy = Copy(item);
        return LockedAsync(() => { _inner.Update(copy); return true; }, ct);
    }

    public Task<bool> RemoveAsync(string id, CancellationToken ct = default) =>
        LockedAsync(() => _inner.Remove(id), ct);

    public void Dispose() => _gate.Dispose();

    public override string ToString() => $"{nameof(SynchronizedOrderStore)} → {_inner}";

    // Токен перевіряється і під час очікування черги, і перед самою операцією: скасований
    // запит не змінить сховище, навіть якщо дочекався своєї черги.
    private async Task<T> LockedAsync<T>(Func<T> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            return action();
        }
        finally
        {
            _gate.Release();
        }
    }

    // Копія через DTO проходить ті самі інваріанти, що й завантаження з файлу.
    private static Order Copy(Order order) => Order.FromDto(order.ToDto());
}
