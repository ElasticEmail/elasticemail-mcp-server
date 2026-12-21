using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol;

namespace ElasticEmail.Mcp.Service;

/// <summary>
/// Reads API v5 responses. A success body is an envelope with the result in "data" (and "page" for lists);
/// a failure is an application/problem+json body with a stable "code".
/// </summary>
public static class ApiResponse
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    /// <summary>
    /// Returns the envelope's data, or throws <see cref="ElasticEmailApiException"/> for a failed call.
    /// </summary>
    public static async Task<JsonElement?> ReadDataAsync(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw ElasticEmailApiException.From(response, body);

        if (string.IsNullOrWhiteSpace(body))
            return null;

        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("data", out var data) ? data.Clone() : null;
    }

    /// <summary>
    /// Returns the envelope's data as JSON text, or throws <see cref="ElasticEmailApiException"/> for a failed call.
    /// </summary>
    public static async Task<string> ReadDataJsonAsync(this HttpResponseMessage response)
    {
        var data = await response.ReadDataAsync();
        return data is null ? string.Empty : JsonSerializer.Serialize(data.Value, Indented);
    }

    /// <summary>
    /// Returns a list response as JSON text: {"data": [...], "page": {"limit", "offset", "has_more", "total"}}.
    /// </summary>
    public static async Task<string> ReadListJsonAsync(this HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw ElasticEmailApiException.From(response, body);

        var envelope = JsonNode.Parse(body) as JsonObject;
        var result = new JsonObject
        {
            ["data"] = envelope?["data"]?.DeepClone() ?? new JsonArray(),
            ["page"] = envelope?["page"]?.DeepClone()
        };

        return result.ToJsonString(Indented);
    }

    /// <summary>
    /// Throws <see cref="ElasticEmailApiException"/> for a failed call.
    /// </summary>
    public static async Task EnsureApiSuccessAsync(this HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
            throw ElasticEmailApiException.From(response, await response.Content.ReadAsStringAsync());
    }
}

/// <summary>
/// A failed API v5 call. The MCP SDK returns the message of an <see cref="McpException"/> to the client as the tool error,
/// so it carries the problem's code and detail (or title).
/// </summary>
public class ElasticEmailApiException(int status, string? code, string? detail, int? retryAfterSeconds, string message)
    : McpException(message)
{
    public int Status { get; } = status;

    /// <summary>
    /// The problem's stable code, e.g. sender_not_verified, validation_failed or rate_limited. Null when the body wasn't problem+json.
    /// </summary>
    public string? Code { get; } = code;

    public string? Detail { get; } = detail;

    /// <summary>
    /// For retryable codes (rate_limited, api_unavailable...): seconds to wait before repeating the same call.
    /// </summary>
    public int? RetryAfterSeconds { get; } = retryAfterSeconds;

    public static ElasticEmailApiException From(HttpResponseMessage response, string? body)
    {
        var status = (int)response.StatusCode;
        string? code = null, title = null, detail = null;
        int? retryAfter = null;

        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                using var document = JsonDocument.Parse(body);
                var root = document.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    code = GetString(root, "code");
                    title = GetString(root, "title");
                    detail = GetString(root, "detail");
                    if (root.TryGetProperty("poll", out var poll) && poll.ValueKind == JsonValueKind.Object &&
                        poll.TryGetProperty("after_seconds", out var after) && after.TryGetInt32(out var seconds))
                    {
                        retryAfter = seconds;
                    }
                }
            }
            catch (JsonException)
            {
                // Not JSON, e.g. a gateway error page.
            }
        }

        var reason = detail ?? title ?? response.ReasonPhrase ?? "request failed";
        var message = code is null
            ? $"Elastic Email API error {status}: {reason}"
            : $"Elastic Email API error {status} {code}: {reason}";
        if (retryAfter is not null)
            message += $" Retry after {retryAfter} seconds.";

        return new ElasticEmailApiException(status, code, detail ?? title, retryAfter, message);
    }

    private static string? GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
