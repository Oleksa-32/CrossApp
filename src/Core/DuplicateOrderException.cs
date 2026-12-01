namespace Core;

/// <summary>
/// Замовлення з таким номером уже існує. Правило «номер унікальний» належить домену, а як саме
/// сховище його помітило (PRIMARY KEY у SQLite, ключ словника в пам'яті) — деталь реалізації,
/// тому кидає цей виняток Infrastructure, а Api перекладає його в 409 Conflict, не знаючи про SQL.
/// </summary>
public sealed class DuplicateOrderException : DomainException
{
    /// <param name="orderId">Номер замовлення, що повторився.</param>
    /// <param name="inner">Технічна причина зі сховища (для журналу, не для клієнта).</param>
    public DuplicateOrderException(string orderId, Exception inner)
        : base($"Замовлення з номером {orderId} уже існує.", inner) =>
        OrderId = orderId;

    /// <summary>Номер замовлення, що повторився.</summary>
    public string OrderId { get; }
}
