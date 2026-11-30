using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CrossApp.Contracts;
using Web.Contracts;

namespace Web.Services;

/// <summary>
/// Типізований HttpClient до Api замовлень. Реєструється через AddHttpClient&lt;OrdersApiClient&gt;:
/// базову адресу (Api:BaseUrl) і тайм-аут задає Program.cs з конфігурації, а екземпляр HttpClient
/// створює IHttpClientFactory — з пулом обробників, тож немає ні вичерпання сокетів від new HttpClient(),
/// ні «вічного» DNS від одного статичного клієнта. Сторінки адреси Api не знають взагалі.
///
/// Усі методи повертають <see cref="ApiResult"/>: сторінка показує повідомлення або помилки полів і
/// не ловить винятків мережі. Виняток пролітає лише один — OperationCanceledException, коли сторінка
/// сама скасувала запит (пішли з неї або почали новий пошук): це не помилка, показувати нічого не треба.
/// </summary>
public sealed class OrdersApiClient(HttpClient http, ILogger<OrdersApiClient> logger)
{
    public const string UnavailableMessage = "Api недоступний. Перевірте, чи запущено src/Api.";
    public const string NotFoundMessage = "Запис не знайдено — можливо, його вже видалили.";
    public const string ValidationMessage = "Дані не пройшли перевірку.";

    /// <summary>Адреса Api з конфігурації — щоб показати її на сторінці, а не вписувати в .razor.</summary>
    public Uri? BaseAddress => http.BaseAddress;

    public Task<ApiResult<PagedResponse<OrderResponse>>> ListAsync(OrderListQuery query, CancellationToken ct = default) =>
        SendAsync<PagedResponse<OrderResponse>>(HttpMethod.Get, query.ToRelativeUrl(), null, ct);

    /// <summary>404 — не виняток, а результат «немає такого» (IsNotFound), сторінка показує це як стан.</summary>
    public Task<ApiResult<OrderResponse>> FindAsync(string id, CancellationToken ct = default) =>
        SendAsync<OrderResponse>(HttpMethod.Get, ItemUrl(id), null, ct);

    public Task<ApiResult<OrderResponse>> CreateAsync(SaveOrderRequest request, CancellationToken ct = default) =>
        SendAsync<OrderResponse>(HttpMethod.Post, OrderQuery.Route, request, ct);

    public Task<ApiResult<OrderResponse>> UpdateAsync(string id, SaveOrderRequest request, CancellationToken ct = default) =>
        SendAsync<OrderResponse>(HttpMethod.Put, ItemUrl(id), request, ct);

    public async Task<ApiResult> DeleteAsync(string id, CancellationToken ct = default) =>
        await SendAsync<object>(HttpMethod.Delete, ItemUrl(id), null, ct);

    public Task<ApiResult<OrderResponse>> ConfirmAsync(string id, CancellationToken ct = default) =>
        SendAsync<OrderResponse>(HttpMethod.Post, $"{ItemUrl(id)}/confirm", null, ct);

    public Task<ApiResult<OrderResponse>> CancelAsync(string id, CancellationToken ct = default) =>
        SendAsync<OrderResponse>(HttpMethod.Post, $"{ItemUrl(id)}/cancel", null, ct);

    /// <summary>GET /health — для головної сторінки: чи відповідає Api за адресою з конфігурації.</summary>
    public async Task<ApiResult> PingAsync(CancellationToken ct = default) =>
        await SendAsync<object>(HttpMethod.Get, "health", null, ct);

    // Id кодується: номер з адресного рядка сторінки не повинен змінити шлях запиту до Api ("../", "?").
    private static string ItemUrl(string id) => $"{OrderQuery.Route}/{Uri.EscapeDataString(id)}";

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, url);
            if (body is not null)
                request.Content = JsonContent.Create(body);   // application/json, camelCase (JsonSerializerDefaults.Web)

            using HttpResponseMessage response = await http.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                T? value = response.StatusCode == HttpStatusCode.NoContent || typeof(T) == typeof(object)
                    ? default
                    : await response.Content.ReadFromJsonAsync<T>(ct);
                return new ApiResult<T>(value, true, StatusCode: (int)response.StatusCode);
            }

            return await FailureAsync<T>(response, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;   // скасувала сама сторінка — не помилка Api
        }
        catch (TaskCanceledException ex)
        {
            // Токен сторінки не скасовано, отже спрацював HttpClient.Timeout (Api:TimeoutSeconds).
            logger.LogWarning(ex, "Api не відповів вчасно: {Method} {Url}", method, url);
            return Unavailable<T>($"Api не відповів за {http.Timeout.TotalSeconds:0} с. Спробуйте ще раз.");
        }
        catch (HttpRequestException ex)
        {
            // Api не запущений (connection refused), неправильна адреса, DNS — відповіді немає зовсім.
            logger.LogWarning(ex, "Api недоступний: {Method} {BaseAddress}{Url}", method, http.BaseAddress, url);
            return Unavailable<T>(UnavailableMessage);
        }
        catch (JsonException ex)
        {
            // 200, але тіло не того формату: контракт розійшовся (інша версія Api, не той сервер на порту).
            logger.LogError(ex, "Відповідь Api не відповідає контракту: {Method} {Url}", method, url);
            return new ApiResult<T>(default, false, "Api повернув дані в неочікуваному форматі.");
        }
    }

    private async Task<ApiResult<T>> FailureAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        int status = (int)response.StatusCode;
        ProblemResponse? problem = await ReadProblemAsync(response, ct);

        return response.StatusCode switch
        {
            // 400: словник errors з ValidationProblem — ключ "Customer", "Lines[0].Quantity" або "$.lines[0].quantity".
            HttpStatusCode.BadRequest => new ApiResult<T>(default, false,
                problem?.Errors is { Count: > 0 } ? ValidationMessage : problem?.Detail ?? ValidationMessage,
                problem?.Errors, status),
            HttpStatusCode.NotFound => new ApiResult<T>(default, false, NotFoundMessage, StatusCode: status),
            // 409: бізнес-правило домену (підтверджене замовлення не редагується) — одне загальне повідомлення.
            HttpStatusCode.Conflict => new ApiResult<T>(default, false,
                problem?.Detail ?? problem?.Title ?? "Операція конфліктує з поточним станом запису.", StatusCode: status),
            // 500 та інші: деталей Api не віддає (лабораторна 10) — лише код і traceId для журналу сервера.
            _ => new ApiResult<T>(default, false,
                $"Сервер повернув {status}." + (problem?.TraceId is { } trace ? $" traceId: {trace}" : ""),
                StatusCode: status)
        };
    }

    // Тіло помилки може бути порожнім (405 без UseStatusCodePages) або не JSON (проксі) — тоді null.
    private static async Task<ProblemResponse?> ReadProblemAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.Content.Headers.ContentLength == 0)
            return null;
        try
        {
            return await response.Content.ReadFromJsonAsync<ProblemResponse>(ct);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return null;
        }
    }

    private static ApiResult<T> Unavailable<T>(string message) => new(default, false, message);
}
