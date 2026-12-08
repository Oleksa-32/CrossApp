using System.Text.Encodings.Web;
using System.Text.Json;
using Api;
using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using Core.Configuration;
using FluentValidation;
using Infrastructure;
using Scalar.AspNetCore;

// Composition root Api (лабораторні 10–13): лише реєстрація сервісів і маршрутів, без бізнес-логіки.
// Залежності: Api → Infrastructure → Core, Api → Contracts. Core не знає ні про EF Core, ні про ASP.NET;
// з лабораторної 13 і Api не згадує EF Core: AddOrderPersistence — єдина точка входу в Infrastructure.
// Blazor-клієнт src/Web (тиждень 12) бачить лише HTTP-контракт: маршрути і JSON з CrossApp.Contracts.
var builder = WebApplication.CreateBuilder(args);

// Документ OpenAPI /openapi/v1.json; заголовок — трансформером документа.
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "CrossApp Orders API";
    document.Info.Description = "CRUD замовлень над Core (варіант «Замовлення»), сховище — SQLite через EF Core. Версія контракту v1: /api/v1/… (лабораторна 13).";
    return Task.CompletedTask;
}));

// Помилки — у форматі RFC 9457. Обробники перевіряються в порядку реєстрації.
// instance (RFC 9457) — шлях запиту, на якому сталася помилка; traceId дописує сам ASP.NET Core.
// Так кожна відповідь-помилка (400, 404, 409, 415, 500) має однаковий набір полів.
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
    context.ProblemDetails.Instance ??= context.HttpContext.Request.Path);
builder.Services.AddExceptionHandler<BadRequestExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();
// Помилка прив'язки (кривий JSON) — виняток і в Production, щоб її оформив BadRequestExceptionHandler,
// а не порожня відповідь 400.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

// Формат JSON контракту — явно, а не «як вийде за замовчуванням» (лабораторна 13, завдання 2.1):
// імена полів camelCase ("customer", "lineTotal"), кирилиця й апостроф як є ("обов'язковий"), а не \u….
// Relaxed-екранування безпечне: відповідь — application/json, у HTML її не вбудовують.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.DictionaryKeyPolicy = null;   // ключі errors — як шлях до поля: "Lines[0].Quantity"
    options.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
});

// Сховище (лабораторні 11, 13): AppDbContext + EfOrderStore реєструє сам шар Infrastructure. Тут видно
// лише, ЯКУ реалізацію обрано; як вона влаштована (EF Core, SQLite, рядок ConnectionStrings:AppDb) —
// деталь Infrastructure. Обробники маршрутів отримують з DI абстракцію Core — IAsyncOrderStore.
builder.Services.AddOrderPersistence();

// Валідатори, годинник і налаштування — Singleton: без стану запиту. Orders:Currency — IOptions.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IValidator<SaveOrderRequest>, SaveOrderRequestValidator>();
builder.Services.AddSingleton<IValidator<ListOrdersQuery>, ListOrdersQueryValidator>();
builder.Services.Configure<OrdersOptions>(builder.Configuration.GetSection("Orders"));

// CORS (лабораторна 12). Браузер дозволяє сторінці з origin Web (схема + хост + порт) читати відповіді
// Api лише тоді, коли Api відповідає заголовком Access-Control-Allow-Origin з цим origin. Потрібно для
// Blazor WebAssembly чи будь-якого JS-клієнта, де HttpClient/fetch виконується в браузері. Для Web у режимі
// InteractiveServer політика не потрібна: там до Api звертається процес Web (server-to-server), а CORS —
// механізм браузера, сервер його не перевіряє. Origin — з конфігурації Cors:WebOrigin (appsettings,
// змінна Cors__WebOrigin); на тижні 14 тут буде адреса розгорнутого Web.
string webOrigin = builder.Configuration["Cors:WebOrigin"] ?? "http://localhost:5090";
builder.Services.AddCors(options => options.AddPolicy(CorsPolicies.Web, policy => policy
    .WithOrigins(webOrigin)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders("Location")));   // заголовок Location відповіді 201 — читабельний і з JS

var app = builder.Build();

// Схема БД — лише міграціями: у Development вони застосовуються під час старту (зручно на захисті),
// у Production — окремим кроком розгортання.
string dataSource = app.Services.InitializeOrderDatabase(applyMigrations: app.Environment.IsDevelopment());
app.Logger.LogInformation("База даних SQLite: {DataSource}", dataSource);

app.UseExceptionHandler();     // виняток → ProblemDetails без stack trace
app.UseStatusCodePages();      // порожні 404/405/415 → теж ProblemDetails
app.UseCors(CorsPolicies.Web); // обов'язково до MapOrders: preflight OPTIONS відповідає саме CORS middleware

// Опис API і UI — лише в Development: у Production це зайва поверхня атаки.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                                                   // /openapi/v1.json
    app.MapScalarApiReference(options => options.WithTitle("CrossApp Orders API"));   // /scalar/v1
}

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" })).ExcludeFromDescription();
app.MapOrders();

app.Logger.LogInformation("CORS: дозволений origin — {Origin}", webOrigin);
app.Run();

// Точка входу для WebApplicationFactory<Program> в tests/Api.Tests (додаткове завдання 4).
public partial class Program;
