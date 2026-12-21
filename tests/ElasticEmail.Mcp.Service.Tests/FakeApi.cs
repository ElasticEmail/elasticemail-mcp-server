using System.Net;
using System.Text;

namespace ElasticEmail.Mcp.Service.Tests;

/// <summary>
/// A recorded API request. The body is read when the request is sent, since the tools dispose their content.
/// </summary>
public record RecordedRequest(HttpMethod Method, Uri Uri, HttpRequestMessage Message, string Body, byte[] RawBody);

/// <summary>
/// Answers every request with the response the test sets, and records the requests.
/// </summary>
public class FakeApiHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public FakeApiHandler Returns(HttpStatusCode status, string body, string contentType = "application/json")
    {
        _responses.Enqueue(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, contentType)
        });
        return this;
    }

    public FakeApiHandler ReturnsData(string dataJson, HttpStatusCode status = HttpStatusCode.OK, string? pageJson = null) =>
        Returns(status, Envelope(dataJson, pageJson));

    public FakeApiHandler ReturnsProblem(HttpStatusCode status, string code, string title, string? detail = null, int? afterSeconds = null)
    {
        var detailJson = detail is null ? "" : $",\"detail\":\"{detail}\"";
        var pollJson = afterSeconds is null ? "" : $",\"poll\":{{\"operation\":\"retry\",\"after_seconds\":{afterSeconds},\"max_attempts\":3}}";
        return Returns(status,
            $"{{\"type\":\"https://docs.elasticemail.com/docs/api-reference/v5/errors#{code}\",\"title\":\"{title}\",\"status\":{(int)status}{detailJson},\"instance\":\"/v5/x\",\"code\":\"{code}\",\"request_id\":\"r1\",\"state\":\"Blocked\",\"blockers\":[],\"next_steps\":[],\"agent_notes\":[]{pollJson},\"locale\":\"en\"}}",
            "application/problem+json");
    }

    public static string Envelope(string dataJson, string? pageJson = null) =>
        $"{{\"state\":\"Complete\",\"data\":{dataJson},\"blockers\":[],\"next_steps\":[],\"agent_notes\":[]{(pageJson is null ? "" : ",\"page\":" + pageJson)},\"locale\":\"en\",\"meta\":{{\"request_id\":\"r1\"}}}}";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var raw = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, request.RequestUri!, request, Encoding.UTF8.GetString(raw), raw));

        if (_responses.Count == 0)
            throw new InvalidOperationException("Unexpected request " + request.Method + " " + request.RequestUri);

        return _responses.Dequeue()(request);
    }
}

public class FakeHttpClientService(FakeApiHandler handler) : IHttpClientService
{
    public const string BaseUrl = "https://api.test/v5/";
    public const string ApiKey = "test-key";

    public HttpClient GetClient()
    {
        var client = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri(BaseUrl) };
        ElasticEmailApi.AddDefaultHeaders(client);
        client.DefaultRequestHeaders.Add("X-Auth-Token", ApiKey);
        return client;
    }
}
