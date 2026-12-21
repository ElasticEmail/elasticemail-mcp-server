using System.Reflection;
using System.Text.Json;
using ModelContextProtocol.Server;
using Xunit;

namespace ElasticEmail.Mcp.Service.Tests;

public class ToolSchemaTests
{
    private static readonly string[] ExpectedTools =
    [
        "add_contact", "add_contacts_to_list", "create_campaign", "create_list", "create_segment", "delete_contacts",
        "fetch_contact_history", "fetch_contacts", "fetch_list", "fetch_list_contacts", "fetch_lists", "fetch_template",
        "fetch_templates", "get_all_campaign_statistics", "get_campaign", "get_campaign_statistics", "get_segment",
        "get_segments", "is_ready", "list_campaigns", "pause_campaign", "remove_contacts_from_list", "send_bulk_emails",
        "send_transactional_email", "update_campaign", "upload_contacts"
    ];

    private static List<McpServerTool> Tools() =>
        typeof(McpSerializationService).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() != null)
            .SelectMany(t => t.GetMethods().Where(m => m.GetCustomAttribute<McpServerToolAttribute>() != null))
            .Select(m => McpServerTool.Create(m, _ => null!, new McpServerToolCreateOptions()))
            .ToList();

    [Fact]
    public void Exposes_the_same_26_tools()
    {
        Assert.Equal(ExpectedTools, Tools().Select(t => t.ProtocolTool.Name).Order());
    }

    /// <summary>
    /// Set SCHEMA_DUMP to a file path to write every tool's input schema, e.g. to compare two versions.
    /// </summary>
    [Fact]
    public void Dumps_input_schemas_when_asked()
    {
        var path = Environment.GetEnvironmentVariable("SCHEMA_DUMP");
        if (path is null)
            return;

        File.WriteAllLines(path, Tools()
            .OrderBy(t => t.ProtocolTool.Name)
            .Select(t => t.ProtocolTool.Name + " " + JsonSerializer.Serialize(t.ProtocolTool.InputSchema)));
    }
}
