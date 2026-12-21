namespace ElasticEmail.Mcp.Service.Models.Emails.Enums;

/// <summary>
/// Type of an email body part in API v5. Templates use <see cref="BodyContentType"/>.
/// </summary>
public enum EmailBodyType
{
    Html,
    PlainText,
    Amp
}
