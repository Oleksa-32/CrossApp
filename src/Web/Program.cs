using Web.Components;
using Web.Services;

// Composition root Blazor-клієнта (лабораторна 12). Режим — Blazor Web App з Interactive Server:
// компоненти і весь C#-код виконуються в процесі Web на сервері, браузер отримує лише HTML і
// дрібні оновлення DOM через SignalR (WebSocket), а події кліків ідуть назад тим самим з'єднанням.
// Web не посилається ні на Core, ні на Infrastructure і не має рядка підключення до БД:
// дані — тільки через HTTP до Api за адресою з конфігурації Api:BaseUrl.
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// .NET 10: перевірка вкладених моделей у формах — кожен рядок замовлення з [ValidatableType].
builder.Services.AddValidation();

// Базова адреса Api — лише з конфігурації: appsettings.json, appsettings.{Environment}.json,
// змінна середовища Api__BaseUrl, аргумент --Api:BaseUrl=… На тижні 14 її підмінить середовище розгортання.
string apiBaseUrl = builder.Configuration["Api:BaseUrl"]
    ?? throw new InvalidOperationException("Не задано Api:BaseUrl (appsettings.json або змінна Api__BaseUrl).");
if (!Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out Uri? apiBase) || apiBase.Scheme is not ("http" or "https"))
    throw new InvalidOperationException($"Api:BaseUrl має бути абсолютною http(s)-адресою, отримано «{apiBaseUrl}».");
// Відносні шляхи "api/v1/orders" додаються до BaseAddress лише тоді, коли та закінчується на "/".
if (!apiBase.AbsoluteUri.EndsWith('/'))
    apiBase = new Uri(apiBase.AbsoluteUri + "/");
TimeSpan apiTimeout = TimeSpan.FromSeconds(builder.Configuration.GetValue("Api:TimeoutSeconds", 10));

// Типізований HttpClient: OrdersApiClient отримує в конструктор HttpClient з уже заданими адресою і
// тайм-аутом. Сам клієнт — Transient, а обробники HTTP повторно використовує IHttpClientFactory.
builder.Services.AddHttpClient<OrdersApiClient>(client =>
{
    client.BaseAddress = apiBase;
    client.Timeout = apiTimeout;
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
// HTTPS-перенаправлення не вмикаю: локально обидва процеси слухають http (5080 і 5090);
// TLS з'явиться під час розгортання на тижні 14.

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Logger.LogInformation("Web → Api: {ApiBaseUrl} (тайм-аут {Timeout} с)", apiBase, apiTimeout.TotalSeconds);
app.Run();
