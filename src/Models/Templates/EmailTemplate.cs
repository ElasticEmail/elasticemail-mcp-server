using ElasticEmail.Mcp.Service.Models.Emails;
using ElasticEmail.Mcp.Service.Models.Templates.Enums;
using Newtonsoft.Json;
using Serilog;

namespace ElasticEmail.Mcp.Service.Models.Templates;

public class EmailTemplate
{
    public required string Name { get; set; }
    public string Subject { get; set; }
    public List<BodyPart> Body { get; set; }
    [JsonProperty("DateAdded")]
    public DateTime?  Added { get; set; }
    [JsonProperty("TemplateType")]
    public TemplateType Type { get; set; }
    [JsonProperty("TemplateScope")]
    public ScopeType Scope { get; set; }

    /// <summary>
    /// Reads a template from the data of an API v5 GET /templates/{templateName} response.
    /// </summary>
    public static EmailTemplate? FromApi(string dataJson, string name)
    {
        EmailTemplate? result = null;
        if (string.IsNullOrEmpty(name))
            return result;

        try
        {
            result = JsonConvert.DeserializeObject<EmailTemplate>(dataJson);
            if (result is null)
                return null;

            if (string.IsNullOrEmpty(result.Name))
                result.Name = name;
        }
        catch (Exception e)
        {
            Log.Error("Can't read email template from API response. {0}", e.Message);
            return null;
        }

        return result;
    }
}
