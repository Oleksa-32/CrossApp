using Api.Contracts;
using FluentValidation;

namespace Api.Validation;

/// <summary>
/// Правила вхідного DTO (завдання 4, перенесене на FluentValidation — додаткове завдання 2).
/// Правила не слабші за інваріанти домену, тому до Order.Create доходять лише коректні дані
/// і порушення дає 400 з переліком полів, а не ArgumentException → 500. Ключі помилок
/// ("Customer", "Lines[0].Quantity") Blazor-форма зможе зіставити з полями.
/// </summary>
public sealed class SaveOrderRequestValidator : AbstractValidator<SaveOrderRequest>
{
    public const int CustomerMaxLength = 50;
    public const int MaxLines = 100;
    // Запас на розбіжність годинників клієнта і сервера: дата «через хвилину» — ще не помилка.
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);
    private static readonly DateTime EarliestDate = new(2000, 1, 1);

    public SaveOrderRequestValidator(TimeProvider clock)
    {
        RuleFor(request => request.Customer)
            .Cascade(CascadeMode.Stop)   // після першої помилки поля решту правил не перевіряти
            .NotEmpty().WithMessage("Клієнт обов'язковий.")
            .MaximumLength(CustomerMaxLength).WithMessage($"Клієнт — до {CustomerMaxLength} символів.")
            .Matches(@"^[\p{L}\p{N}-]+$").WithMessage("Клієнт може містити лише літери, цифри та дефіс.");

        RuleFor(request => request.CreatedAt)
            .Must(date => date >= EarliestDate && NotInFuture(date!.Value, clock))
            .When(request => request.CreatedAt is not null)
            .WithMessage("Дата створення не може бути в майбутньому чи раніше 2000 року.");

        RuleFor(request => request.Lines)
            .Cascade(CascadeMode.Stop)   // інакше Must отримав би null і кинув NullReferenceException
            .NotEmpty().WithMessage("Замовлення має містити хоча б один рядок.")
            .Must(lines => lines.Count <= MaxLines).WithMessage($"Не більше {MaxLines} рядків у замовленні.");

        RuleForEach(request => request.Lines)
            .NotNull().WithMessage("Рядок замовлення не може бути null.")
            .SetValidator(new SaveOrderLineRequestValidator());
    }

    /// <summary>
    /// Лабораторна 12 (виправлення): сервер створює замовлення з локальним часом (clock.GetLocalNow(),
    /// без зсуву в JSON), тож і «зараз» для порівняння має бути локальним. Раніше дата порівнювалася з
    /// UTC, і на машині з UTC+2 PUT з тією самою createdAt, яку щойно повернув GET, давав 400 «дата в
    /// майбутньому». Помітив Blazor-форма редагування: вона надсилає дату назад без змін.
    /// Дата з "Z" (Kind = Utc) порівнюється з UTC.
    /// </summary>
    private static bool NotInFuture(DateTime date, TimeProvider clock)
    {
        DateTime now = date.Kind == DateTimeKind.Utc
            ? clock.GetUtcNow().UtcDateTime
            : clock.GetLocalNow().DateTime;
        return date <= now + ClockSkew;
    }
}

/// <summary>Правила одного рядка; дзеркалять Product.Create і OrderLine.Create з Core.</summary>
public sealed class SaveOrderLineRequestValidator : AbstractValidator<SaveOrderLineRequest>
{
    public const int ProductIdMaxLength = 20;
    public const int ProductNameMaxLength = 200;
    public const int MaxQuantity = 10_000;
    public const decimal MaxUnitPrice = 1_000_000m;

    public SaveOrderLineRequestValidator()
    {
        RuleFor(line => line.ProductId)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Ідентифікатор товару обов'язковий.")
            .MaximumLength(ProductIdMaxLength).WithMessage($"Ідентифікатор товару — до {ProductIdMaxLength} символів.")
            .Matches(@"^[\p{L}\p{N}-]+$").WithMessage("Ідентифікатор товару — лише літери, цифри та дефіс.");

        RuleFor(line => line.ProductName)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Назва товару обов'язкова.")
            .MaximumLength(ProductNameMaxLength).WithMessage($"Назва товару — до {ProductNameMaxLength} символів.");

        RuleFor(line => line.UnitPrice)
            .GreaterThan(0).WithMessage("Ціна має бути додатною.")
            .LessThanOrEqualTo(MaxUnitPrice).WithMessage($"Ціна не може перевищувати {MaxUnitPrice:0}.");

        RuleFor(line => line.Quantity)
            .GreaterThan(0).WithMessage("Кількість має бути більшою за нуль.")
            .LessThanOrEqualTo(MaxQuantity).WithMessage($"Кількість — не більше {MaxQuantity}.");
    }
}
