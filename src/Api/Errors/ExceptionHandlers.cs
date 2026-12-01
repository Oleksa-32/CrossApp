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
/// Додаткове завдання 3: порушене бізнес-правило (PUT підтвердженого замовлення, повторне
/// підтвердження) — це не помилка сервера, а конфлікт із поточним станом ресурсу: 409 Conflict.
/// Повідомлення DomainException написане для людини, тому його можна показати як detail.
/// </summary>
public sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DomainException domain)
            return false;

        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Конфлікт із поточним станом замовлення.",
                Detail = domain.Message
            }
        });
    }
}

/// <summary>
/// Лабораторна 11: порушення UNIQUE / PRIMARY KEY у SQLite (SQLITE_CONSTRAINT = 19) — це конфлікт
/// із даними, що вже є в базі, а не збій сервера: 409 замість 500 з текстом «UNIQUE constraint failed».
/// Виняток шукається по ланцюжку InnerException: EfOrderStore загортає DbUpdateException в
/// InvalidOperationException за контрактом IAsyncOrderStore. Назви таблиць і SQL клієнт не бачить.
/// </summary>
public sealed class UniqueConstraintExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (!IsUniqueViolation(exception))
            return false;

        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Запис з таким ключем уже існує.",
                Detail = "Дані конфліктують із наявним записом у базі. Оновіть дані й повторіть запит."
            }
        });
    }

    private static bool IsUniqueViolation(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19, SqliteExtendedErrorCode: 1555 or 2067 })
                return true;
        }

        return false;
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
