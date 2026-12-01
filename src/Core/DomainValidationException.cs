namespace Core;

/// <summary>
/// Дані ззовні (запит Api, файл імпорту) порушують інваріант сутності: порожній клієнт, кількість
/// ≤ 0, від'ємна ціна. На відміну від базового <see cref="DomainException"/> (дія недопустима в
/// поточному СТАНІ замовлення), тут винні самі ДАНІ — повтор того самого запиту дасть ту саму
/// помилку. Тому Api відповідає 400, а не 409.
/// </summary>
public sealed class DomainValidationException : DomainException
{
    /// <param name="field">Шлях до поля в термінах домену: "CustomerId", "Lines[0].Quantity".</param>
    /// <param name="message">Повідомлення для людини.</param>
    /// <param name="inner">Початковий ArgumentException з фабрики сутності.</param>
    public DomainValidationException(string field, string message, Exception inner) : base(message, inner) =>
        Field = field;

    /// <summary>Поле, яке не пройшло перевірку домену.</summary>
    public string Field { get; }
}
