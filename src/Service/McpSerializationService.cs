using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ElasticEmail.Mcp.Service;

public class McpSerializationService
{
    private JsonSerializerOptions _options = new JsonSerializerOptions
    {
        IncludeFields = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        // API v5 enums are strings, e.g. "Html" or "Draft"
        Converters = { new JsonStringEnumConverter() }
    };

    public StringContent ToJsonContent(object obj)
    {
        var json = JsonSerializer.Serialize(obj, _options);
        var content = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        return content;
    }

    public T DeserializeWithHtml<T>(string json)
    {
        return JsonSerializer.Deserialize<T>(json, _options);
    }
}
