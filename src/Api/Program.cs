using System.Text.Encodings.Web;
using Api;
using Api.Contracts;
using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using Core.Abstractions;
using Core.Configuration;
using FluentValidation;
using Infrastructure;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

// Composition root Api (лабораторні 10–12): лише реєстрація сервісів і маршрутів, без бізнес-логіки.
// Залежності: Api → Infrastructure → Core, Api → Contracts. Core не знає ні про EF Core, ні про ASP.NET.
// Blazor-клієнт src/Web (тиждень 12) бачить лише HTTP-контракт: маршрути і JSON з CrossApp.Contracts.
var builder = WebApplication.CreateBuilder(args);

// Документ OpenAPI /openapi/v1.json; заголовок — трансформером документа.
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "CrossApp Orders API";
    document.Info.Description = "CRUD замовлень над Core (варіант «Замовлення»), сховище — SQLite через EF Core. Лабораторні 10–11.";
    return Task.CompletedTask;
}));

// Помилки — у форматі RFC 9457. Обробники перевіряються в порядку реєстрації.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BadRequestExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddExceptionHandler<UniqueConstraintExceptionHandler>();
builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();
// Помилка прив'язки (кривий JSON) — виняток і в Production, щоб її оформив BadRequestExceptionHandler,
// а не порожня відповідь 400.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

// Кирилиця, апостроф і тире у відповідях як є ("обов'язковий"), а не '…; назви полів —
// camelCase (типово). Relaxed-екранування безпечне: відповідь — application/json, у HTML її не вбудовують.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping);

// Сховище (лабораторна 11): SQLite через EF Core. Рядок підключення — ConnectionStrings:AppDb
// (appsettings, змінна ConnectionStrings__AppDb, --ConnectionStrings:AppDb=…); відносний шлях — від
// ContentRootPath. Конфігурацію читає фабрика опцій, тобто після того, як свої джерела додали всі
// (зокрема WebApplicationFactory у тестах). Опції будуються один раз (optionsLifetime: Singleton),
// а сам DbContext — Scoped: свій екземпляр на кожен HTTP-запит, бо він не потокобезпечний.
builder.Services.AddDbContext<AppDbContext>(
    (services, options) => options.UseSqlite(SqliteConnectionStrings.Resolve(
        services.GetRequiredService<IConfiguration>().GetConnectionString("AppDb"),
        services.GetRequiredService<IHostEnvironment>().ContentRootPath)),
    contextLifetime: ServiceLifetime.Scoped,
    optionsLifetime: ServiceLifetime.Singleton);
// Замість SynchronizedOrderStore(InMemoryOrderStore) тижня 10 — та сама абстракція з Core, інша реалізація.
// Scoped, як і контекст, від якого вона залежить (Singleton з Scoped-залежністю — captive dependency).
builder.Services.AddScoped<IAsyncOrderStore, EfOrderStore>();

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

// Схема БД — лише міграціями. У Development вони застосовуються під час старту (зручно на захисті),
// у Production — окремим кроком: dotnet ef database update / migrations script / bundle.
using (IServiceScope scope = app.Services.CreateScope())
{
    AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    app.Logger.LogInformation("База даних SQLite: {DataSource}", db.Database.GetDbConnection().DataSource);
    if (app.Environment.IsDevelopment())
        db.Database.Migrate();
}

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
