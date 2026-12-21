using System.Net.Http.Headers;
using ElasticEmail.Mcp.Service.Models.Emails;
using System.ComponentModel;
using ElasticEmail.Mcp.Service.Utilities;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using Serilog;
using File = ElasticEmail.Mcp.Service.Models.Emails.File;

namespace ElasticEmail.Mcp.Service.Tools;

[McpServerToolType]
public class EmailSending(
    IHttpClientService httpClientService,
    McpSerializationService mcpSerializationService)
{
    [McpServerTool, Description("Send bulk emails")]
    public async Task<string> SendBulkEmails([Description("Input email data: content, recipients list, subject")] InputEmailData emailData)
    {
        emailData = VerifySender(emailData);

        EmailMessageData messageData = emailData.ConvertToEmailData();
        return await Send("emails", messageData, emailData.Attachments, "bulk emails");
    }

    [McpServerTool, Description("Send transactional email")]
    public async Task<string> SendTransactionalEmail(InputEmailData data)
    {
        data = VerifySender(data);

        TransactionalEmailMessageData emailData = data.ConvertToTransactionalEmailData();
        return await Send("emails/transactional", emailData, data.Attachments, "transactional email");
    }

    /// <summary>
    /// Sends the message as JSON, or, with attachments, as multipart/form-data to the with-attachments endpoint:
    /// a "message" part with the JSON and one "attachments" part per file.
    /// Returns the API's data: {TransactionId, MessageId}.
    /// </summary>
    private async Task<string> Send(string path, EmailMessageCore message, List<File>? attachments, string kind)
    {
        using var httpClient = httpClientService.GetClient();
        using var jsonContent = mcpSerializationService.ToJsonContent(message);

        HttpResponseMessage result;
        if (attachments is { Count: > 0 })
        {
            using var multipartContent = new MultipartFormDataContent();
            multipartContent.Add(jsonContent, "message");
            foreach (var file in attachments)
            {
                var fileContent = new ByteArrayContent(file.Data ?? []);
                fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                multipartContent.Add(fileContent, "attachments", string.IsNullOrWhiteSpace(file.FileName) ? "attachment" : file.FileName);
            }

            result = await httpClient.PostAsync(path + "/with-attachments", multipartContent);
        }
        else
        {
            result = await httpClient.PostAsync(path, jsonContent);
        }

        if (!result.IsSuccessStatusCode)
        {
            Log.Error(@"Sending {0} failed. {1}", kind, result.StatusCode);
        }

        return await result.ReadDataJsonAsync();
    }

    /// <summary>
    /// API v5 has no account endpoint, so the server can't look up the account's default sender any more.
    /// Without From, the API takes the sender from the template named in TemplateName.
    /// </summary>
    private static InputEmailData VerifySender(InputEmailData data)
    {
        if (data is null)
        {
            Log.Error("No input data provided");
            throw new McpException("No input data provided");
        }

        if (string.IsNullOrWhiteSpace(data.From) && string.IsNullOrWhiteSpace(data.TemplateName))
        {
            Log.Error("No sender provided.");
            throw new McpException("Can't send email with empty sender. Please provide the sender (an address on a verified domain) in input data, or a template that has a sender.");
        }

        return data;
    }
}
