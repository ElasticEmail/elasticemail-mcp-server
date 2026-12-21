using System.Net;
using System.Text.Json;
using ElasticEmail.Mcp.Service.Tools;
using Xunit;

namespace ElasticEmail.Mcp.Service.Tests;

public class ContactsManagementTests
{
    private readonly FakeApiHandler _api = new();
    private readonly ContactsManagement _tool;

    public ContactsManagementTests()
    {
        _tool = new ContactsManagement(new FakeHttpClientService(_api), new McpSerializationService());
    }

    [Fact]
    public async Task FetchContacts_returns_data_and_page()
    {
        _api.ReturnsData("[{\"Email\":\"a@example.com\"}]", pageJson: "{\"limit\":5,\"offset\":0,\"has_more\":true}");

        var result = await _tool.FetchContacts(5);

        Assert.Equal("https://api.test/v5/contacts?limit=5", _api.Requests[0].Uri.ToString());
        using var json = JsonDocument.Parse(result);
        Assert.Equal("a@example.com", json.RootElement.GetProperty("data")[0].GetProperty("Email").GetString());
        Assert.True(json.RootElement.GetProperty("page").GetProperty("has_more").GetBoolean());
    }

    [Fact]
    public async Task FetchContactHistory_escapes_the_email()
    {
        _api.ReturnsData("[]");

        await _tool.FetchContactHistory("a+b@example.com");

        Assert.Equal("/v5/contacts/a%2Bb%40example.com/history", _api.Requests[0].Uri.AbsolutePath);
    }

    [Fact]
    public async Task Lists_use_the_v5_lists_paths()
    {
        _api.ReturnsData("[]").ReturnsData("{\"Name\":\"vip\"}").ReturnsData("[]");

        await _tool.FetchLists();
        var list = await _tool.FetchList("vip list");
        await _tool.FetchListContacts("vip");

        Assert.Equal("/v5/lists", _api.Requests[0].Uri.AbsolutePath);
        Assert.Equal("/v5/lists/vip%20list", _api.Requests[1].Uri.AbsolutePath);
        Assert.Equal("/v5/lists/vip/contacts", _api.Requests[2].Uri.AbsolutePath);
        Assert.Contains("\"Name\": \"vip\"", list);
    }

    [Fact]
    public async Task CreateList_posts_Name_and_Emails()
    {
        _api.ReturnsData("{\"List\":{\"Name\":\"beta\"},\"Contacts\":[]}", HttpStatusCode.Created);

        await _tool.CreateList("beta", ["a@example.com"]);

        var request = _api.Requests[0];
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/v5/lists", request.Uri.AbsolutePath);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("beta", body.RootElement.GetProperty("Name").GetString());
        Assert.Equal("a@example.com", body.RootElement.GetProperty("Emails")[0].GetString());
        Assert.False(body.RootElement.TryGetProperty("ListName", out _));
    }

    [Fact]
    public async Task AddContactsToList_posts_Emails()
    {
        _api.ReturnsData("{\"List\":{\"Name\":\"beta\"},\"Contacts\":[]}");

        await _tool.AddContactsToList("beta", ["a@example.com"]);

        Assert.Equal("/v5/lists/beta/contacts", _api.Requests[0].Uri.AbsolutePath);
        Assert.Contains("\"Emails\"", _api.Requests[0].Body);
    }

    [Fact]
    public async Task RemoveContactsFromList_by_emails_and_by_rule()
    {
        _api.ReturnsData("{\"List\":{\"Name\":\"beta\"},\"Contacts\":[]}").ReturnsData("{\"Name\":\"beta\"}", HttpStatusCode.Accepted);

        Assert.True(await _tool.RemoveContactsFromList("beta", ["a@example.com"], null));
        Assert.True(await _tool.RemoveContactsFromList("beta", null, "Status = 'Bounced'"));

        Assert.Equal("/v5/lists/beta/contacts/remove", _api.Requests[0].Uri.AbsolutePath);
        Assert.Contains("\"Emails\"", _api.Requests[0].Body);
        Assert.Equal("/v5/lists/beta/contacts/remove/by-rule", _api.Requests[1].Uri.AbsolutePath);
        Assert.Contains("\"Rule\"", _api.Requests[1].Body);
        Assert.DoesNotContain("\"Emails\"", _api.Requests[1].Body);
    }

    [Fact]
    public async Task AddContact_posts_ContactsToAdd()
    {
        _api.ReturnsData("{\"Contacts\":[]}");

        Assert.True(await _tool.AddContact("a@example.com", "Ann", "Lee"));

        var request = _api.Requests[0];
        Assert.Equal("/v5/contacts", request.Uri.AbsolutePath);
        using var body = JsonDocument.Parse(request.Body);
        var contact = body.RootElement.GetProperty("Contacts")[0];
        Assert.Equal("a@example.com", contact.GetProperty("Email").GetString());
        Assert.Equal("Ann", contact.GetProperty("FirstName").GetString());
    }

    [Fact]
    public async Task AddContact_failure_is_a_tool_error_with_the_code()
    {
        _api.ReturnsProblem(HttpStatusCode.Forbidden, "contact_limit_reached", "The account cannot hold this many contacts.");

        var error = await Assert.ThrowsAsync<ElasticEmailApiException>(() => _tool.AddContact("a@example.com"));

        Assert.Equal("contact_limit_reached", error.Code);
        Assert.Contains("The account cannot hold this many contacts.", error.Message);
    }

    [Fact]
    public async Task DeleteContacts_by_emails_and_by_rule()
    {
        _api.ReturnsData("{\"Contacts\":[]}").ReturnsData("{\"Count\":3}");

        Assert.True(await _tool.DeleteContacts(["a@example.com"], null));
        Assert.True(await _tool.DeleteContacts(null, "Status = 'Bounced'"));

        Assert.Equal("/v5/contacts/delete", _api.Requests[0].Uri.AbsolutePath);
        Assert.Equal("/v5/contacts/delete/by-rule", _api.Requests[1].Uri.AbsolutePath);
    }

    [Fact]
    public async Task DeleteContacts_with_both_rule_and_emails_is_refused_locally()
    {
        Assert.False(await _tool.DeleteContacts(["a@example.com"], "Status = 'Bounced'"));
        Assert.Empty(_api.Requests);
    }

    [Fact]
    public async Task UploadContacts_creates_a_missing_list_then_sends_the_raw_file()
    {
        _api.ReturnsProblem(HttpStatusCode.NotFound, "list_not_found", "No list with this name exists on the account.")
            .ReturnsData("{\"List\":{\"Name\":\"imported\"},\"Contacts\":[]}", HttpStatusCode.Created)
            .ReturnsData("{\"FileName\":\"c.csv\",\"ListName\":\"imported\"}", HttpStatusCode.Accepted);

        var csv = "Email\na@example.com\n";
        var result = await _tool.UploadContacts("c.csv", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(csv)), "imported");

        Assert.Equal("Success", result);
        Assert.Equal("/v5/lists/imported", _api.Requests[0].Uri.AbsolutePath);
        Assert.Equal(HttpMethod.Post, _api.Requests[1].Method);
        Assert.Equal("/v5/lists", _api.Requests[1].Uri.AbsolutePath);

        var import = _api.Requests[2];
        Assert.Equal("https://api.test/v5/contacts/import?listName=imported", import.Uri.ToString());
        Assert.Equal(csv, import.Body);
        Assert.Equal("text/csv", import.Message.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("attachment; filename=\"c.csv\"", import.Message.Content.Headers.ContentDisposition!.ToString());
    }

    [Fact]
    public async Task UploadContacts_reports_the_problem_code()
    {
        _api.ReturnsData("{\"Name\":\"imported\"}")
            .ReturnsProblem(HttpStatusCode.UnsupportedMediaType, "unsupported_media_type", "The request body is missing or its content type is not supported.");

        var result = await _tool.UploadContacts("c.csv", Convert.ToBase64String([1]), "imported");

        Assert.StartsWith("Failed to import contact from file c.csv to list imported. Elastic Email API error 415 unsupported_media_type:", result);
    }
}
