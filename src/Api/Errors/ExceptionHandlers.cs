using System.Text.Json;
using Core;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Api.Errors;

/// <summary>
/// Тіло запиту не розібралося: немає тіла, кривий JSON, "quantity": "abc" (завдання 7, самоперевірка 3).
/// Обробник маршруту при цьому не викликався. Відповідь — 400 у форматі ValidationProblemDetails:
/// ключ — шлях до поля в JSON ($.lines[0].quantity), повідомлення — без тексту винятку.
/// </summary>
public sealed class BadRequestExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not BadHttpRequestException badRequest)
            return false;

        httpContext.Response.StatusCode = badRequest.StatusCode;   // 400, а для іншого Content-Type — 415
        ProblemDetails problem = badRequest.InnerException is JsonException { Path: { } path }
            ? new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                [path] = ["Значення має неправильний тип або формат."]
            })
            : new ProblemDetails();

        problem.Status = badRequest.StatusCode;
        problem.Title = "Некоректний запит.";
        problem.Detail = badRequest.StatusCode switch
        {
            StatusCodes.Status415UnsupportedMediaType => "Очікую тіло з Content-Type: application/json.",
            _ when badRequest.InnerException is JsonException => "Тіло запиту не є коректним JSON або має поля неправильного типу.",
            _ => "Тіло запиту відсутнє або параметр маршруту чи рядка запиту має неправильний формат."
        };

        return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem });
    }
}

/// <summary>
/// Єдиний переклад доменних винятків з Core у HTTP (лабораторна 13, завдання 2.3). Core кидає
/// винятки своєю мовою, а статус обирає лише цей обробник — тим самим форматом ProblemDetails:
/// <list type="bullet">
/// <item><see cref="DomainValidationException"/> — дані порушують інваріант сутності → 400 з errors[поле];</item>
/// <item><see cref="DuplicateOrderException"/> — номер уже зайнятий → 409;</item>
/// <item>будь-який інший <see cref="DomainException"/> — дія недопустима в поточному стані → 409.</item>
/// </list>
/// Повідомлення доменних винятків написані для людини, тому їх можна показати як detail.
/// </summary>
public sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DomainException domain)
            return false;

        ProblemDetails problem = domain switch
        {
            DomainValidationException invalid => new ValidationProblemDetails(
                new Dictionary<string, string[]> { [invalid.Field] = [invalid.Message] })
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Дані не відповідають правилам домену.",
                Detail = invalid.Message
            },
            DuplicateOrderException duplicate => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Запис з таким ключем уже існує.",
                Detail = duplicate.Message
            },
            _ => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Конфлікт із поточним станом замовлення.",
                Detail = domain.Message
            }
        };

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem });
    }
}

/// <summary>
/// Усе інше — 500 без жодних деталей: ні типу винятку, ні стека, ні шляхів з диска (завдання 7).
/// Подробиці потрапляють лише в журнал сервера; клієнт отримує traceId, за яким їх знайти.
/// </summary>
public sealed class UnhandledExceptionHandler(IProblemDetailsService problemDetails, ILogger<UnhandledExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        logger.LogError(exception, "Необроблена помилка під час {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Внутрішня помилка сервера.",
                Detail = "Запит не виконано. Повідомте адміністратору traceId з цієї відповіді."
            }
        });
    }
}
