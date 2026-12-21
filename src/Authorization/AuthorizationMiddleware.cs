using System.Globalization;
using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Serilog;

namespace ElasticEmail.Mcp.Service.Authorization;

public class AuthorizationMiddleware
{
    private readonly RequestDelegate _next;
    private const string ApiKeyName = "X-Auth-Token";
    private const int NotAuthorizedResponseCode = 401;
    private const int ServiceUnavailableResponseCode = 503;
    private readonly HttpClient _httpClient;
    private readonly IMemoryCache _cache;

    [ActivatorUtilitiesConstructor]
    public AuthorizationMiddleware(RequestDelegate next, IMemoryCache cache, IConfiguration configuration)
        : this(next, cache, new HttpClient { BaseAddress = ElasticEmailApi.BaseAddress(configuration) })
    {
    }

    /// <summary>
    /// Used by tests to pass an HttpClient with its BaseAddress set.
    /// </summary>
    public AuthorizationMiddleware(RequestDelegate next, IMemoryCache cache, HttpClient httpClient)
    {
        _next = next;
        _cache = cache;
        _httpClient = httpClient;
        ElasticEmailApi.AddDefaultHeaders(_httpClient);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue(ApiKeyName, out var extractedApiKey))
        {
            context.Response.StatusCode = NotAuthorizedResponseCode;
            await context.Response.WriteAsync("API Key was not provided");
            return;
        }

        var check = await CheckApiKey(extractedApiKey);
        if (check == ApiKeyCheck.Invalid)
        {
            context.Response.StatusCode = NotAuthorizedResponseCode;
            await context.Response.WriteAsync("Unauthorized client");
            return;
        }

        if (check == ApiKeyCheck.Unknown)
        {
            context.Response.StatusCode = ServiceUnavailableResponseCode;
            await context.Response.WriteAsync("Could not verify the API key: the Elastic Email API did not answer. Try again later.");
            return;
        }

        var sessionKey = $"apikey_{extractedApiKey}";
        if (!_cache.TryGetValue(sessionKey, out var sessionData))
        {
            _cache.Set(sessionKey, extractedApiKey,TimeSpan.FromMinutes(30));
        }

        await _next(context);
    }

    public enum ApiKeyCheck
    {
        Valid,
        Invalid,
        Unknown
    }

    /// <summary>
    /// Confirms the api key is recognized by API v5.
    /// Every v5 endpoint requires some access level, so there is no call that needs only a valid key. API v5 checks
    /// the key before its access levels: 401 (unauthenticated) means the key is missing, wrong or expired, while
    /// 403 means a valid key without the access level that endpoint needs. So the key is valid unless the API answers 401.
    /// GET /statistics for the last minute is a single small summary, readable with the ViewReports level.
    /// </summary>
    /// <param name="clientApiKey">Api key from mcp request header</param>
    /// <returns>Whether the api key is valid, or Unknown when the API couldn't tell (429, 5xx, no connection)</returns>
    public async Task<ApiKeyCheck> CheckApiKey(string? clientApiKey)
    {
        if (string.IsNullOrWhiteSpace(clientApiKey))
            return ApiKeyCheck.Invalid;

        var from = DateTime.UtcNow.AddMinutes(-1).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Get, "statistics?from=" + Uri.EscapeDataString(from));
        request.Headers.Add(ApiKeyName, clientApiKey);

        try
        {
            using var result = await _httpClient.SendAsync(request);
            Log.Information("Security call status: " + result.StatusCode);

            if (result.IsSuccessStatusCode || result.StatusCode == HttpStatusCode.Forbidden)
                return ApiKeyCheck.Valid;

            if (result.StatusCode == HttpStatusCode.Unauthorized)
                return ApiKeyCheck.Invalid;

            return ApiKeyCheck.Unknown;
        }
        catch (Exception ex)
        {
            Log.Error(ex.Message);
            return ApiKeyCheck.Unknown;
        }
    }
}
