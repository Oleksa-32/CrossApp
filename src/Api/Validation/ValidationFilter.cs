using FluentValidation;
using FluentValidation.Results;

namespace Api.Validation;

/// <summary>
/// Фільтр кінцевої точки (додаткове завдання 2): знаходить серед аргументів обробника об'єкт
/// типу T, перевіряє його валідатором із DI і, якщо є помилки, повертає 400 ValidationProblem —
/// обробник тоді взагалі не викликається. Один фільтр обслуговує будь-який DTO:
/// .AddEndpointFilter&lt;ValidationFilter&lt;SaveOrderRequest&gt;&gt;().
/// </summary>
public sealed class ValidationFilter<T>(IValidator<T> validator) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        // Порожнє тіло сюди не доходить: прив'язка параметра вже відповіла 400 (BadRequestExceptionHandler).
        if (context.Arguments.OfType<T>().FirstOrDefault() is not { } argument)
            return await next(context);

        ValidationResult result = await validator.ValidateAsync(argument, context.HttpContext.RequestAborted);
        return result.IsValid
            ? await next(context)
            : TypedResults.ValidationProblem(result.ToDictionary(), title: "Дані не пройшли перевірку.");
    }
}
