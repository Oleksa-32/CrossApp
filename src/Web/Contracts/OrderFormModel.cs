using System.ComponentModel.DataAnnotations;
using CrossApp.Contracts;

namespace Web.Contracts;

/// <summary>
/// Модель форми замовлення (аналог ProductModel з умови для варіанта «Замовлення»). Це не DTO Api:
/// сетери публічні, бо EditForm прив'язує до них поля вводу, а рядки — змінний список (динамічні рядки).
/// Атрибути DataAnnotations — для зручності користувача (помилка видна одразу, без запиту); остаточні
/// правила все одно перевіряють Api (FluentValidation) і домен (Order.Create / AddLine). Тому тут лише
/// очевидні правила — обов'язковість, довжина, межі чисел. Правило «клієнт — лише літери, цифри, дефіс»
/// навмисно лишено тільки на сервері: його порушення показує, як форма відображає 400 від Api.
/// [Microsoft.Extensions.Validation.ValidatableType] (.NET 10, Microsoft.Extensions.Validation) — DataAnnotationsValidator перевіряє
/// і вкладені об'єкти: кожен <see cref="OrderLineFormModel"/> у списку <see cref="Lines"/>.
/// </summary>
#pragma warning disable ASP0029 // ValidatableType — експериментальний API .NET 10
[Microsoft.Extensions.Validation.ValidatableType]
#pragma warning restore ASP0029
public sealed class OrderFormModel
{
    [Display(Name = "Клієнт")]
    [Required(ErrorMessage = "Клієнт обов'язковий.")]
    [StringLength(50, ErrorMessage = "Клієнт — до 50 символів.")]
    public string Customer { get; set; } = "";

    /// <summary>Необов'язкова: порожня в новому замовленні — сервер поставить поточний час.</summary>
    [Display(Name = "Дата створення")]
    public DateTime? CreatedAt { get; set; }

    [Display(Name = "Рядки")]
    [MinLength(1, ErrorMessage = "Додайте хоча б один рядок.")]
    public List<OrderLineFormModel> Lines { get; set; } = [new()];

    /// <summary>
    /// Попередня сума для підказки під формою. Остаточну суму рахує домен на сервері й повертає
    /// в OrderResponse.Total — саме її показує список; клієнт її не надсилає.
    /// </summary>
    public decimal PreviewTotal => Lines.Sum(line => line.LineTotal);

    public SaveOrderRequest ToRequest() => new(
        Customer.Trim(),
        CreatedAt,
        Lines.Select(line => new SaveOrderLineRequest(
                line.ProductId.Trim(), line.ProductName.Trim(), line.UnitPrice, line.Quantity))
            .ToList());

    public static OrderFormModel From(OrderResponse order) => new()
    {
        Customer = order.Customer,
        CreatedAt = order.CreatedAt,
        Lines = order.Lines
            .Select(line => new OrderLineFormModel
            {
                ProductId = line.ProductId,
                ProductName = line.ProductName,
                UnitPrice = line.UnitPrice,
                Quantity = line.Quantity
            })
            .ToList()
    };
}

/// <summary>Один рядок форми: товар, назва, ціна, кількість.</summary>
public sealed class OrderLineFormModel
{
    [Display(Name = "Артикул")]
    [Required(ErrorMessage = "Артикул обов'язковий.")]
    [StringLength(20, ErrorMessage = "Артикул — до 20 символів.")]
    public string ProductId { get; set; } = "";

    [Display(Name = "Назва товару")]
    [Required(ErrorMessage = "Назва товару обов'язкова.")]
    [StringLength(200, ErrorMessage = "Назва — до 200 символів.")]
    public string ProductName { get; set; } = "";

    [Display(Name = "Ціна")]
    [Range(0.01, 1_000_000, ErrorMessage = "Ціна — від 0,01 до 1 000 000.")]
    public decimal UnitPrice { get; set; }

    [Display(Name = "Кількість")]
    [Range(1, 10_000, ErrorMessage = "Кількість — від 1 до 10 000.")]
    public int Quantity { get; set; } = 1;

    /// <summary>Підказка для рядка форми; від'ємна кількість (її відхилить перевірка) суму не зменшує.</summary>
    public decimal LineTotal => UnitPrice * Math.Max(Quantity, 0);
}
