namespace Web.Contracts;

/// <summary>
/// Результат виклику Api для сторінки: успіх, повідомлення для людини, словник помилок полів (400) і
/// HTTP-код. Сторінки не ловлять HttpRequestException і не розбирають статуси — це робить
/// OrdersApiClient, а компонент лише показує Message або Errors. StatusCode = null — відповіді не було
/// зовсім (Api не запущений, мережа, тайм-аут).
/// </summary>
public record ApiResult(
    bool Ok,
    string? Message = null,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    int? StatusCode = null)
{
    public bool IsNotFound => StatusCode == 404;
    public bool IsConflict => StatusCode == 409;
    public bool HasFieldErrors => Errors is { Count: > 0 };
    public bool IsUnavailable => !Ok && StatusCode is null;
}

/// <summary>Результат з тілом відповіді: OrderResponse, сторінка списку тощо.</summary>
public sealed record ApiResult<T>(
    T? Value,
    bool Ok,
    string? Message = null,
    IReadOnlyDictionary<string, string[]>? Errors = null,
    int? StatusCode = null) : ApiResult(Ok, Message, Errors, StatusCode);

/// <summary>
/// Тіло помилки Api у форматі RFC 9457 (ProblemDetails / ValidationProblemDetails). Імена полів JSON —
/// camelCase, а System.Net.Http.Json читає їх без урахування регістру, тож атрибути не потрібні.
/// </summary>
public sealed record ProblemResponse(
    string? Title,
    string? Detail,
    int? Status,
    Dictionary<string, string[]>? Errors,
    string? TraceId);
