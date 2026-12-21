using ElasticEmail.Mcp.Service.Models.Emails;
using ElasticEmail.Mcp.Service.Models.Emails.Enums;

namespace ElasticEmail.Mcp.Service.Utilities;

public static class InputEmailDataExtensions
{
    /// <summary>
    /// Builds an API v5 BulkEmail: one recipient entry per address.
    /// </summary>
    public static EmailMessageData ConvertToEmailData(this InputEmailData data)
    {
        var requiredData = new EmailMessageData
        {
            Recipients = (data.To ?? []).Select(GetRecipient).ToList(),
            Content = GetContent(data)
        };

        return requiredData;
    }

    /// <summary>
    /// Builds an API v5 TransactionalEmail: all addresses in Recipients.To.
    /// </summary>
    public static TransactionalEmailMessageData ConvertToTransactionalEmailData(this InputEmailData data)
    {
        var requiredData = new TransactionalEmailMessageData
        {
            Recipients = new TransactionalRecipient { To = data.To ?? [] },
            Content = GetContent(data)
        };

        return requiredData;
    }

    private static EmailRecipient GetRecipient(string email)
    {
        return new EmailRecipient { Email = email };
    }

    /// <summary>
    /// Files are not part of the JSON message in API v5; they go as multipart parts (see EmailSending).
    /// A template is sent by name: the API uses its body, subject and sender for the parts left out.
    /// </summary>
    private static EmailContent GetContent(InputEmailData data)
    {
        return new EmailContent
        {
            From = string.IsNullOrWhiteSpace(data.From) ? null : data.From,
            Subject = string.IsNullOrWhiteSpace(data.Subject) ? null : data.Subject,
            Body = GetBody(data.Content),
            TemplateName = string.IsNullOrWhiteSpace(data.TemplateName) ? null : data.TemplateName
        };
    }

    private static List<EmailBodyPart>? GetBody(string? content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        var part = new EmailBodyPart
        {
            ContentType = SetContentType(content),
            Content = content
        };

        return [part];
    }

    private static EmailBodyType SetContentType(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return EmailBodyType.PlainText;
        }

        content = content.ToLowerInvariant();

        return content switch
        {
            var c when c.Contains("<html") ||
                       c.Contains("<!doctype html") ||
                       c.Contains("<head") ||
                       c.Contains("<body") ||
                       c.Contains("<div") ||
                       c.Contains("<p>") ||
                       c.Contains("<span") ||
                       c.Contains("<h1") ||
                       c.Contains("<h2") ||
                       c.Contains("<h3") => EmailBodyType.Html,
            _ => EmailBodyType.PlainText
        };
    }
}
