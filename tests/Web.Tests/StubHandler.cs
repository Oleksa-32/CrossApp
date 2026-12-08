using System.Net;
using System.Text;

namespace Web.Tests;

/// <summary>
/// Підставний HttpMessageHandler: віддає заготовлену відповідь (або кидає виняток) і запам'ятовує
/// запит. Так OrdersApiClient перевіряється без мережі й без запущеного Api.
/// </summary>
internal sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }
    public string? LastBody { get; private set; }

    public static StubHandler Json(HttpStatusCode status, string json, string mediaType = "application/json") =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, mediaType)
        }));

    public static StubHandler Status(HttpStatusCode status) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status)));

    public static StubHandler Throws(Exception exception) => new((_, _) => throw exception);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        LastRequest = request;
        LastBody = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
        return await respond(request, ct);
    }
}
