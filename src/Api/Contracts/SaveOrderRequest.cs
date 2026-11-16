using Core.Domain;
using Core.Dto;

namespace Api.Contracts;

/// <summary>
/// Вхідний DTO для POST і PUT. Містить лише те, що задає клієнт: номер замовлення, стан і
/// суми призначає сервер. Правила полів перевіряє SaveOrderRequestValidator (FluentValidation,
/// додаткове завдання 2) у фільтрі кінцевої точки — до виклику обробника.
/// </summary>
/// <param name="Customer">Ідентифікатор клієнта: обов'язковий, до 50 символів.</param>
/// <param name="CreatedAt">Момент створення. Необов'язковий: у POST без нього береться поточний
/// час сервера, у PUT — лишається дата наявного замовлення.</param>
/// <param name="Lines">Рядки замовлення; порожнім список бути не може (правило варіанта).</param>
public sealed record SaveOrderRequest(
    string Customer,
    DateTime? CreatedAt,
    IReadOnlyList<SaveOrderLineRequest> Lines)
{
    /// <summary>Нове замовлення-чернетка; інваріанти ще раз перевіряють Order.Create і AddLine.</summary>
    public Order ToNewOrder(string id, DateTime now)
    {
        Order order = Order.Create(id, Customer, CreatedAt ?? now);
        foreach (OrderLineDto line in ToLineDtos())
            order.AddLine(line.ProductId, line.ProductName, line.UnitPrice, line.Quantity);
        return order;
    }

    /// <summary>Повна заміна наявного замовлення (PUT): нова версія з тим самим номером.</summary>
    public Order ToRevisionOf(Order existing) =>
        existing.Revise(Customer, CreatedAt ?? existing.CreatedOn, ToLineDtos());

    private IEnumerable<OrderLineDto> ToLineDtos() =>
        Lines.Select(line => new OrderLineDto(line.ProductId, line.ProductName, line.UnitPrice, line.Quantity));
}

/// <summary>Рядок замовлення у запиті: товар, назва і ціна на момент продажу, кількість.</summary>
public sealed record SaveOrderLineRequest(
    string ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity);
