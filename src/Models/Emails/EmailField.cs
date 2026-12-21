namespace ElasticEmail.Mcp.Service.Models.Emails;

/// <summary>
/// A merge field or header. API v5 takes these as arrays of {Name, Value}.
/// </summary>
public class EmailField
{
    public required string Name { get; set; }
    public string? Value { get; set; }
}
