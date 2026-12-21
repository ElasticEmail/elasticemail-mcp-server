namespace ElasticEmail.Mcp.Service.Models.Emails.Enums;

public enum EncodingType
{
    /// <summary>
    /// Encoding of the email is provided by the sender and not altered.
    /// </summary>
    UserProvided = -1,

    /// <summary>
    /// Encoding of the email is in 7bit format.
    /// </summary>
    SevenBit = 1,

    /// <summary>
    /// Encoding of the email is in 8bit format.
    /// </summary>
    EightBit = 2,

    /// <summary>
    /// Encoding of the email is in QuotedPrintable format.
    /// </summary>
    QuotedPrintable = 3,

    /// <summary>
    /// Encoding of the email is in Base64 format.
    /// </summary>
    Base64 = 4,

    /// <summary>
    /// Encoding of the email is in Uue format.
    /// </summary>
    Uue = 5
}
