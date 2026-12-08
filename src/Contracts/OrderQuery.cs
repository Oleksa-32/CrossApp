namespace CrossApp.Contracts;

/// <summary>
/// Маршрут і параметри рядка запиту списку замовлень (лабораторна 12, додаткове завдання 2):
/// GET /api/v1/orders?page=1&amp;pageSize=20&amp;search=…&amp;sort=-createdAt. Пошук, сортування і
/// розбиття на сторінки виконує Api (у SQL), а не браузер: клієнт лише передає параметри.
/// </summary>
public static class OrderQuery
{
    /// <summary>Відносний шлях ресурсу (без початкового "/", щоб коректно додаватися до BaseAddress).
    /// Єдине джерело маршруту і для Api (MapGroup), і для Web (HttpClient).</summary>
    public const string Route = ApiVersions.V1Prefix + "/orders";

    public const string Page = "page";
    public const string PageSize = "pageSize";
    public const string Search = "search";
    public const string Sort = "sort";

    public const int MaxPageSize = 100;
}

/// <summary>
/// Версії HTTP-контракту (лабораторна 13, додаткове завдання 3). Версія — частина шляху:
/// /api/v1/orders. Поки контракт змінюється лише сумісно (нове необов'язкове поле, новий маршрут),
/// v1 лишається тією самою. Несумісна зміна (перейменування чи видалення поля, інший тип, інший
/// сенс коду відповіді) — це вже v2: нова група маршрутів поруч, а v1 працює далі без змін, доки
/// ним користуються клієнти, і прибирається лише після оголошеного терміну підтримки.
/// </summary>
public static class ApiVersions
{
    public const string V1 = "v1";

    /// <summary>Префікс маршрутів першої версії без початкового "/": "api/v1".</summary>
    public const string V1Prefix = "api/" + V1;
}

/// <summary>
/// Ключі сортування для параметра sort: поле за зростанням або з префіксом "-" — за спаданням
/// ("total" — від меншої суми, "-total" — від більшої). Без параметра — <see cref="Default"/>.
/// </summary>
public static class OrderSortKeys
{
    public const string DescendingPrefix = "-";

    public const string CreatedAt = "createdAt";
    public const string Id = "id";
    public const string Customer = "customer";
    public const string Total = "total";

    /// <summary>Новіші замовлення спершу — так само, як було до появи параметра sort.</summary>
    public const string Default = DescendingPrefix + CreatedAt;

    public static readonly IReadOnlyList<string> Fields = [CreatedAt, Id, Customer, Total];

    /// <summary>Усі допустимі значення параметра: "createdAt", "-createdAt", "id", "-id", …</summary>
    public static readonly IReadOnlyList<string> All =
        Fields.SelectMany(field => new[] { field, DescendingPrefix + field }).ToArray();

    public static string Descending(string field) => DescendingPrefix + field;

    public static bool IsDescending(string key) => key.StartsWith(DescendingPrefix, StringComparison.Ordinal);

    /// <summary>Назва поля без префікса напрямку: "-total" → "total".</summary>
    public static string FieldOf(string key) => IsDescending(key) ? key[DescendingPrefix.Length..] : key;

    public static bool IsValid(string? key) => key is null || All.Contains(key, StringComparer.OrdinalIgnoreCase);
}
