namespace CrossApp.Contracts;

/// <summary>
/// Вхідний DTO для POST і PUT /api/v1/orders. Містить лише те, що задає клієнт: номер замовлення,
/// стан і суми призначає сервер (захист від over-posting). Правила полів перевіряє Api
/// (SaveOrderRequestValidator) — у контракті їх немає, бо остаточне слово завжди за сервером.
/// Перетворення в доменний Order — розширення в Api (OrderMapping), не тут: Web не має бачити Core.
/// </summary>
/// <param name="Customer">Ідентифікатор клієнта: обов'язковий, до 50 символів.</param>
/// <param name="CreatedAt">Момент створення. Необов'язковий: у POST без нього береться поточний
/// час сервера, у PUT — лишається дата наявного замовлення.</param>
/// <param name="Lines">Рядки замовлення; порожнім список бути не може (правило варіанта).</param>
public sealed record SaveOrderRequest(
    string Customer,
    DateTime? CreatedAt,
    IReadOnlyList<SaveOrderLineRequest> Lines);

/// <summary>Рядок замовлення у запиті: товар, назва і ціна на момент продажу, кількість.</summary>
public sealed record SaveOrderLineRequest(
    string ProductId,
    string ProductName,
    decimal UnitPrice,
    int Quantity);
