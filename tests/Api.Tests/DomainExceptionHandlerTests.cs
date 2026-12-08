using System.Net;
using System.Text.Json;
using Api.Errors;
using Core;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Api.Tests;

/// <summary>
/// Лабораторна 13, завдання 2.3: доменні винятки не протікають як 500. Обробник перевіряється
/// напряму, бо FluentValidation в Api не пропускає до домену даних, що порушують його інваріанти:
/// DomainValidationException — це захист «у глибину», і його переклад мусить бути правильним.
/// </summary>
public sealed class DomainExceptionHandlerTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private async Task<(int Status, JsonElement Body)> HandleAsync(Exception exception)
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        var http = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        http.Request.Path = "/api/v1/orders";
        using var body = new MemoryStream();
        http.Response.Body = body;

        var handler = ActivatorUtilities.CreateInstance<DomainExceptionHandler>(scope.ServiceProvider);
        Assert.True(await handler.TryHandleAsync(http, exception, CancellationToken.None));

        body.Position = 0;
        return (http.Response.StatusCode, JsonDocument.Parse(body).RootElement.Clone());
    }

    [Fact]
    public async Task DomainValidation_Becomes400_WithErrorsForField()
    {
        var invalid = new DomainValidationException("Lines[0].Quantity", "Кількість має бути більшою за нуль",
            new ArgumentOutOfRangeException("quantity"));

        (int status, JsonElement body) = await HandleAsync(invalid);

        Assert.Equal((int)HttpStatusCode.BadRequest, status);
        Assert.Equal(400, body.GetProperty("status").GetInt32());
        Assert.True(body.GetProperty("errors").TryGetProperty("Lines[0].Quantity", out _));
    }

    [Fact]
    public async Task StateConflict_Becomes409_WithDomainMessageAsDetail()
    {
        (int status, JsonElement body) = await HandleAsync(new DomainException("Замовлення O-1 вже підтверджено"));

        Assert.Equal((int)HttpStatusCode.Conflict, status);
        Assert.Equal("Замовлення O-1 вже підтверджено", body.GetProperty("detail").GetString());
        Assert.False(body.TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task NotDomainException_IsLeftToNextHandler()
    {
        using IServiceScope scope = _factory.Services.CreateScope();
        var handler = ActivatorUtilities.CreateInstance<DomainExceptionHandler>(scope.ServiceProvider);

        Assert.False(await handler.TryHandleAsync(new DefaultHttpContext(), new IOException("диск"), CancellationToken.None));
    }
}
