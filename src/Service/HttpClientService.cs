namespace ElasticEmail.Mcp.Service;

public interface IHttpClientService
{
    HttpClient GetClient();
}

public class HttpClientService(IHttpClientFactory httpClientFactory, IHttpContextAccessor httpContextAccessor, IConfiguration configuration) : IHttpClientService
{
    private const string ClientName = "McpToolsClient";

    public HttpClient GetClient()
    {
        var client = httpClientFactory.CreateClient(ClientName);
        var httpContext = httpContextAccessor.HttpContext;
        string? authToken = httpContext?.Request.Headers["X-Auth-Token"].FirstOrDefault();

        client.BaseAddress = ElasticEmailApi.BaseAddress(configuration);
        ElasticEmailApi.AddDefaultHeaders(client);
        client.DefaultRequestHeaders.Remove("X-Auth-Token");
        client.DefaultRequestHeaders.Add("X-Auth-Token", authToken);

        return client;
    }
}

public static class ElasticEmailApi
{
    /// <summary>
    /// Configuration key of the API base URL. Set it with the ElasticEmail__ApiBaseUrl environment variable.
    /// </summary>
    public const string BaseUrlSetting = "ElasticEmail:ApiBaseUrl";

    public const string DefaultBaseUrl = "https://api.elasticemail.com/v5/";

    /// <summary>
    /// The API v5 base address, always ending with a slash, so relative paths such as "emails/transactional" keep the /v5 prefix.
    /// </summary>
    public static Uri BaseAddress(IConfiguration? configuration)
    {
        var url = configuration?[BaseUrlSetting];
        if (string.IsNullOrWhiteSpace(url))
            url = DefaultBaseUrl;

        return new Uri(url.EndsWith('/') ? url : url + "/");
    }

    public static void AddDefaultHeaders(HttpClient client)
    {
        client.DefaultRequestHeaders.Remove("Accept");
        client.DefaultRequestHeaders.Add("Accept", "application/json, application/problem+json");
    }

    /// <summary>
    /// Escapes a name or an email address for use as one path segment.
    /// </summary>
    public static string Segment(string value) => Uri.EscapeDataString(value);
}
