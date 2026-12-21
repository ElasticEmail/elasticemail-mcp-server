using System.Net;
using System.Text.Json;
using ElasticEmail.Mcp.Service.Models.Emails;
using ElasticEmail.Mcp.Service.Tools;
using ModelContextProtocol;
using Xunit;
using File = ElasticEmail.Mcp.Service.Models.Emails.File;

namespace ElasticEmail.Mcp.Service.Tests;

public class EmailSendingTests
{
    private const string SendResult = "{\"TransactionId\":\"t-1\",\"MessageId\":\"m-1\"}";

    private readonly FakeApiHandler _api = new();
    private readonly EmailSending _tool;

    public EmailSendingTests()
    {
        _tool = new EmailSending(new FakeHttpClientService(_api), new McpSerializationService());
    }

    [Fact]
    public async Task Transactional_posts_a_v5_TransactionalEmail_and_returns_data()
    {
        _api.ReturnsData(SendResult, HttpStatusCode.Accepted);

        var result = await _tool.SendTransactionalEmail(new InputEmailData
        {
            From = "sender@example.com",
            To = ["john@example.com", "jane@example.com"],
            Subject = "Hello",
            Content = "<p>Hi</p>"
        });

        var request = Assert.Single(_api.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.test/v5/emails/transactional", request.Uri.ToString());
        Assert.Equal(FakeHttpClientService.ApiKey, request.Message.Headers.GetValues("X-Auth-Token").Single());

        using var body = JsonDocument.Parse(request.Body);
        var root = body.RootElement;
        Assert.Equal(["john@example.com", "jane@example.com"], root.GetProperty("Recipients").GetProperty("To").EnumerateArray().Select(e => e.GetString()));
        var content = root.GetProperty("Content");
        Assert.Equal("sender@example.com", content.GetProperty("From").GetString());
        Assert.Equal("Hello", content.GetProperty("Subject").GetString());
        var part = Assert.Single(content.GetProperty("Body").EnumerateArray());
        Assert.Equal("Html", part.GetProperty("ContentType").GetString());
        Assert.Equal("<p>Hi</p>", part.GetProperty("Content").GetString());
        Assert.False(content.TryGetProperty("Attachments", out _));
        Assert.False(content.TryGetProperty("TemplateName", out _));
        Assert.False(root.TryGetProperty("Options", out _));

        using var data = JsonDocument.Parse(result);
        Assert.Equal("t-1", data.RootElement.GetProperty("TransactionId").GetString());
        Assert.Equal("m-1", data.RootElement.GetProperty("MessageId").GetString());
    }

    [Fact]
    public async Task Plain_text_content_is_sent_as_PlainText()
    {
        _api.ReturnsData(SendResult, HttpStatusCode.Accepted);

        await _tool.SendTransactionalEmail(new InputEmailData { From = "s@example.com", To = ["a@example.com"], Content = "Just text" });

        using var body = JsonDocument.Parse(_api.Requests[0].Body);
        Assert.Equal("PlainText", body.RootElement.GetProperty("Content").GetProperty("Body")[0].GetProperty("ContentType").GetString());
    }

    [Fact]
    public async Task Bulk_posts_a_v5_BulkEmail_with_one_recipient_entry_per_address()
    {
        _api.ReturnsData(SendResult, HttpStatusCode.Accepted);

        var result = await _tool.SendBulkEmails(new InputEmailData
        {
            From = "sender@example.com",
            To = ["john@example.com", "jane@example.com"],
            Subject = "News",
            Content = "Plain news"
        });

        var request = Assert.Single(_api.Requests);
        Assert.Equal("https://api.test/v5/emails", request.Uri.ToString());
        using var body = JsonDocument.Parse(request.Body);
        var recipients = body.RootElement.GetProperty("Recipients").EnumerateArray().ToList();
        Assert.Equal(2, recipients.Count);
        Assert.Equal("john@example.com", recipients[0].GetProperty("Email").GetString());
        Assert.False(recipients[0].TryGetProperty("Fields", out _));
        Assert.Contains("t-1", result);
    }

    [Fact]
    public async Task Template_is_sent_by_name_without_a_body_and_without_a_template_lookup()
    {
        _api.ReturnsData(SendResult, HttpStatusCode.Accepted);

        await _tool.SendTransactionalEmail(new InputEmailData { To = ["a@example.com"], TemplateName = "welcome" });

        var request = Assert.Single(_api.Requests);
        using var body = JsonDocument.Parse(request.Body);
        var content = body.RootElement.GetProperty("Content");
        Assert.Equal("welcome", content.GetProperty("TemplateName").GetString());
        Assert.False(content.TryGetProperty("Body", out _));
        Assert.False(content.TryGetProperty("From", out _));
    }

    [Fact]
    public async Task Attachments_go_as_multipart_parts_to_with_attachments()
    {
        _api.ReturnsData(SendResult, HttpStatusCode.Accepted);

        await _tool.SendTransactionalEmail(new InputEmailData
        {
            From = "s@example.com",
            To = ["a@example.com"],
            Content = "See attached",
            Attachments = [new File { FileName = "report.txt", Data = "hello file"u8.ToArray() }]
        });

        var request = Assert.Single(_api.Requests);
        Assert.Equal("https://api.test/v5/emails/transactional/with-attachments", request.Uri.ToString());
        Assert.StartsWith("multipart/form-data", request.Message.Content!.Headers.ContentType!.ToString());
        Assert.Contains("name=message", request.Body);
        Assert.Contains("\"Recipients\"", request.Body);
        Assert.Contains("name=attachments; filename=report.txt", request.Body);
        Assert.Contains("hello file", request.Body);
        Assert.DoesNotContain("BinaryContent", request.Body);
    }

    [Fact]
    public async Task Bulk_attachments_go_to_emails_with_attachments()
    {
        _api.ReturnsData(SendResult, HttpStatusCode.Accepted);

        await _tool.SendBulkEmails(new InputEmailData
        {
            From = "s@example.com",
            To = ["a@example.com"],
            Content = "See attached",
            Attachments = [new File { FileName = "a.pdf", Data = [1, 2, 3] }]
        });

        Assert.Equal("https://api.test/v5/emails/with-attachments", _api.Requests[0].Uri.ToString());
    }

    [Fact]
    public async Task Problem_json_becomes_a_tool_error_with_code_and_detail()
    {
        _api.ReturnsProblem(HttpStatusCode.Forbidden, "sender_not_verified",
            "The account may only send from verified addresses, and this address is not verified.",
            "sender@unverified.com is not verified.");

        var error = await Assert.ThrowsAsync<ElasticEmailApiException>(() => _tool.SendTransactionalEmail(
            new InputEmailData { From = "sender@unverified.com", To = ["a@example.com"], Content = "x" }));

        Assert.IsAssignableFrom<McpException>(error);
        Assert.Equal(403, error.Status);
        Assert.Equal("sender_not_verified", error.Code);
        Assert.Equal("Elastic Email API error 403 sender_not_verified: sender@unverified.com is not verified.", error.Message);
    }

    [Fact]
    public async Task Missing_sender_and_template_fails_before_calling_the_api()
    {
        var error = await Assert.ThrowsAsync<McpException>(() => _tool.SendTransactionalEmail(
            new InputEmailData { To = ["a@example.com"], Content = "x" }));

        Assert.Contains("empty sender", error.Message);
        Assert.Empty(_api.Requests);
    }
}
