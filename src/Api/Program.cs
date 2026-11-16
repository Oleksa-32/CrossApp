using System.Text.Encodings.Web;
using Api;
using Api.Contracts;
using Api.Endpoints;
using Api.Errors;
using Api.Validation;
using Core.Configuration;
using FluentValidation;
using Scalar.AspNetCore;

// Composition root Api (лабораторна 10): лише реєстрація сервісів і маршрутів, без бізнес-логіки.
var builder = WebApplication.CreateBuilder(args);

// Документ OpenAPI /openapi/v1.json; заголовок — трансформером документа.
builder.Services.AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
{
    document.Info.Title = "CrossApp Orders API";
    document.Info.Description = "CRUD замовлень над Core (варіант «Замовлення»), лабораторна 10.";
    return Task.CompletedTask;
}));

// Помилки — у форматі RFC 9457. Обробники перевіряються в порядку реєстрації.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BadRequestExceptionHandler>();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();
// Помилка прив'язки (кривий JSON) — виняток і в Production, щоб її оформив BadRequestExceptionHandler,
// а не порожня відповідь 400.
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);

// Кирилиця, апостроф і тире у відповідях як є ("обов'язковий"), а не '…; назви полів —
// camelCase (типово). Relaxed-екранування безпечне: відповідь — application/json, у HTML її не вбудовують.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping);

// Життєві цикли: сховище і валідатори — Singleton (один на застосунок, без стану запиту;
// сховище потокобезпечне), TimeProvider.System — Singleton. Налаштування Orders:Currency — IOptions.
builder.Services.AddOrderStorage();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IValidator<SaveOrderRequest>, SaveOrderRequestValidator>();
builder.Services.AddSingleton<IValidator<ListOrdersQuery>, ListOrdersQueryValidator>();
builder.Services.Configure<OrdersOptions>(builder.Configuration.GetSection("Orders"));

var app = builder.Build();

app.UseExceptionHandler();     // виняток → ProblemDetails без stack trace
app.UseStatusCodePages();      // порожні 404/405/415 → теж ProblemDetails

// Опис API і UI — лише в Development: у Production це зайва поверхня атаки.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();                                                   // /openapi/v1.json
    app.MapScalarApiReference(options => options.WithTitle("CrossApp Orders API"));   // /scalar/v1
}

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" })).ExcludeFromDescription();
app.MapOrders();

app.Run();

// Точка входу для WebApplicationFactory<Program> в tests/Api.Tests (додаткове завдання 4).
public partial class Program;
