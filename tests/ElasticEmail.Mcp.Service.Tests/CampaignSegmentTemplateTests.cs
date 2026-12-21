using System.Net;
using System.Text.Json;
using ElasticEmail.Mcp.Service.Data;
using ElasticEmail.Mcp.Service.Models.Campaign;
using ElasticEmail.Mcp.Service.Models.Campaign.Enums;
using ElasticEmail.Mcp.Service.Models.Emails.Enums;
using ElasticEmail.Mcp.Service.Models.Segments;
using ElasticEmail.Mcp.Service.Models.Templates.Enums;
using ElasticEmail.Mcp.Service.Tools;
using Xunit;

namespace ElasticEmail.Mcp.Service.Tests;

public class CampaignManagementTests
{
    private readonly FakeApiHandler _api = new();
    private readonly CampaignManagement _tool;

    public CampaignManagementTests()
    {
        _tool = new CampaignManagement(new FakeHttpClientService(_api), new McpSerializationService());
    }

    private static Campaign NewCampaign() => new()
    {
        Name = "Spring sale",
        Status = CampaignStatus.Draft,
        Recipients = new CampaignRecipient { ListNames = ["vip"], SegmentNames = [] },
        Content = [new CampaignTemplate { From = "s@example.com", Subject = "Sale", TemplateName = "spring", Poolname = "pool1" }]
    };

    [Fact]
    public async Task CreateCampaign_posts_CampaignToSave_with_string_enums_and_PoolName()
    {
        _api.ReturnsData("{\"Name\":\"Spring sale\",\"Status\":\"Draft\"}", HttpStatusCode.Created);

        var result = await _tool.CreateCampaign(NewCampaign());

        var request = _api.Requests[0];
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/v5/campaigns", request.Uri.AbsolutePath);
        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        Assert.Equal("Draft", root.GetProperty("Status").GetString());
        Assert.Equal("None", root.GetProperty("Options").GetProperty("DeliveryOptimization").GetString());
        Assert.Equal("vip", root.GetProperty("Recipients").GetProperty("ListNames")[0].GetString());
        var content = root.GetProperty("Content")[0];
        Assert.Equal("pool1", content.GetProperty("PoolName").GetString());
        Assert.False(content.TryGetProperty("Poolname", out _));
        Assert.Equal("s@example.com", content.GetProperty("ReplyTo").GetString());
        Assert.Contains("\"Status\": \"Draft\"", result);
    }

    [Fact]
    public async Task UpdateCampaign_uses_PUT_on_the_campaign_name()
    {
        _api.ReturnsData("{\"Name\":\"Spring sale\"}");

        await _tool.UpdateCampaign(NewCampaign());

        Assert.Equal(HttpMethod.Put, _api.Requests[0].Method);
        Assert.Equal("/v5/campaigns/Spring%20sale", _api.Requests[0].Uri.AbsolutePath);
    }

    [Fact]
    public async Task UpdateCampaign_failure_is_a_tool_error()
    {
        _api.ReturnsProblem(HttpStatusCode.Conflict, "campaign_not_editable", "Only Active and Paused campaigns can be updated.");

        var error = await Assert.ThrowsAsync<ElasticEmailApiException>(() => _tool.UpdateCampaign(NewCampaign()));

        Assert.Equal("campaign_not_editable", error.Code);
    }

    [Fact]
    public async Task PauseCampaign_uses_PUT_pause()
    {
        _api.ReturnsData("{\"Name\":\"x\"}");

        Assert.True(await _tool.PauseCampaign("x"));

        Assert.Equal(HttpMethod.Put, _api.Requests[0].Method);
        Assert.Equal("/v5/campaigns/x/pause", _api.Requests[0].Uri.AbsolutePath);
    }

    [Fact]
    public async Task PauseCampaign_failure_is_a_tool_error()
    {
        _api.ReturnsProblem(HttpStatusCode.Conflict, "campaign_not_pausable", "Only Active, Processing and Sending campaigns can be paused.");

        var error = await Assert.ThrowsAsync<ElasticEmailApiException>(() => _tool.PauseCampaign("x"));

        Assert.Equal("campaign_not_pausable", error.Code);
    }

    [Fact]
    public async Task Reads_use_v5_paths_and_unwrap_data()
    {
        _api.ReturnsData("[]", pageJson: "{\"limit\":50,\"offset\":0,\"has_more\":false}")
            .ReturnsData("{\"Name\":\"x\"}")
            .ReturnsData("{\"Delivered\":10}")
            .ReturnsData("[{\"Delivered\":10}]");

        var list = await _tool.ListCampaigns();
        await _tool.GetCampaign("x");
        var stats = await _tool.GetCampaignStatistics("x");
        await _tool.GetAllCampaignStatistics();

        Assert.Equal("/v5/campaigns", _api.Requests[0].Uri.AbsolutePath);
        Assert.Equal("/v5/campaigns/x", _api.Requests[1].Uri.AbsolutePath);
        Assert.Equal("/v5/statistics/campaigns/x", _api.Requests[2].Uri.AbsolutePath);
        Assert.Equal("/v5/statistics/campaigns", _api.Requests[3].Uri.AbsolutePath);
        Assert.Contains("\"page\"", list);
        using var json = JsonDocument.Parse(stats);
        Assert.Equal(10, json.RootElement.GetProperty("Delivered").GetInt32());
    }
}

public class SegmentsManagementTests
{
    [Fact]
    public async Task Segments_use_v5_paths()
    {
        var api = new FakeApiHandler()
            .ReturnsData("{\"Name\":\"engaged\",\"Rule\":\"Status = 'Engaged'\"}", HttpStatusCode.Created)
            .ReturnsData("[]")
            .ReturnsData("{\"Name\":\"engaged\"}");
        var tool = new SegmentsManagement(new FakeHttpClientService(api), new McpSerializationService());

        await tool.CreateSegment(new Segment { Name = "engaged", Rule = "Status = 'Engaged'" });
        await tool.GetSegments();
        await tool.GetSegment("engaged");

        Assert.Equal(HttpMethod.Post, api.Requests[0].Method);
        Assert.Equal("/v5/segments", api.Requests[0].Uri.AbsolutePath);
        Assert.Contains("\"Rule\"", api.Requests[0].Body);
        Assert.Equal("/v5/segments", api.Requests[1].Uri.AbsolutePath);
        Assert.Equal("/v5/segments/engaged", api.Requests[2].Uri.AbsolutePath);
    }
}

public class TemplatesManagementTests
{
    [Fact]
    public async Task FetchTemplate_maps_the_v5_template()
    {
        var api = new FakeApiHandler().ReturnsData(
            "{\"TemplateType\":\"DragDropEditor\",\"Name\":\"welcome\",\"DateAdded\":\"2026-01-02T03:04:05Z\",\"Subject\":\"Hi\"," +
            "\"Body\":[{\"ContentType\":\"HTML\",\"Content\":\"<p>Hi</p>\"}],\"TemplateScope\":\"Global\"}");
        var service = new FakeHttpClientService(api);
        var tool = new TemplatesManagement(service, new TemplatesDataService(service));

        var template = await tool.FetchTemplate("welcome");

        Assert.Equal("/v5/templates/welcome", api.Requests[0].Uri.AbsolutePath);
        Assert.NotNull(template);
        Assert.Equal("welcome", template.Name);
        Assert.Equal("Hi", template.Subject);
        Assert.Equal(TemplateType.DragDropEditor, template.Type);
        Assert.Equal(ScopeType.Global, template.Scope);
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), template.Added!.Value.ToUniversalTime());
        Assert.Equal(BodyContentType.HTML, Assert.Single(template.Body).ContentType);
    }

    [Fact]
    public async Task FetchTemplate_missing_is_a_tool_error()
    {
        var api = new FakeApiHandler().ReturnsProblem(HttpStatusCode.NotFound, "template_name_not_found", "No template with this name exists on the account.");
        var service = new FakeHttpClientService(api);
        var tool = new TemplatesManagement(service, new TemplatesDataService(service));

        var error = await Assert.ThrowsAsync<ElasticEmailApiException>(() => tool.FetchTemplate("nope"));

        Assert.Equal("template_name_not_found", error.Code);
    }

    [Fact]
    public async Task FetchTemplates_repeats_array_query_parameters()
    {
        var api = new FakeApiHandler().ReturnsData("[]", pageJson: "{\"limit\":50,\"offset\":0,\"has_more\":false}");
        var service = new FakeHttpClientService(api);
        var tool = new TemplatesManagement(service, new TemplatesDataService(service));

        await tool.FetchTemplates([ScopeType.Personal, ScopeType.Global], [TemplateType.RawHTML]);

        Assert.Equal("/v5/templates", api.Requests[0].Uri.AbsolutePath);
        Assert.Equal("?scopeType=Personal&scopeType=Global&templateTypes=RawHTML", api.Requests[0].Uri.Query);
    }
}

public class HealthCheckTests
{
    [Fact]
    public async Task IsReady_reads_one_list()
    {
        var api = new FakeApiHandler().ReturnsData("[]");

        Assert.Equal("healthy", await new HealthCheck(new FakeHttpClientService(api)).IsReady());
        Assert.Equal("https://api.test/v5/lists?limit=1", api.Requests[0].Uri.ToString());
    }
}
