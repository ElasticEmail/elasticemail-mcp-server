using System.ComponentModel;
using System.Net;
using System.Net.Http.Headers;
using ElasticEmail.Mcp.Service.Models.Contacts;
using ModelContextProtocol.Server;
using Serilog;

namespace ElasticEmail.Mcp.Service.Tools;

[McpServerToolType]
public class ContactsManagement(IHttpClientService httpClientService, McpSerializationService mcpSerializationService)
{
    [McpServerTool, Description("Fetch existing contacts. By default get 20 contacts but number may be changed.")]
    public async Task<string> FetchContacts(int limit = 20)
    {
        using var httpClient = httpClientService.GetClient();

        var result = await httpClient.GetAsync("contacts?limit=" + limit);
        if (!result.IsSuccessStatusCode)
        {
            Log.Error("Failed to fetch contacts. {0}", result.StatusCode);
        }

        var contacts = await result.ReadListJsonAsync();
        Log.Information("Contacts fetched! " + contacts);
        return contacts;
    }

    [McpServerTool, Description("Get contact history by email address")]
    public async Task<string> FetchContactHistory(string email)
    {
        if (string.IsNullOrEmpty(email))
        {
            Log.Error("Can't fetch contact history. Email is empty.");
            return string.Empty;
        }

        using var httpClient = httpClientService.GetClient();
        var result = await httpClient.GetAsync("contacts/" + ElasticEmailApi.Segment(email) + "/history");
        if (!result.IsSuccessStatusCode)
        {
            Log.Error("Failed to fetch contact history. {0} {1}", result.StatusCode, result.ReasonPhrase);
        }

        return await result.ReadListJsonAsync();
    }

    [McpServerTool, Description("Fetch existing lists")]
    public async Task<string> FetchLists()
    {
        using var httpClient = httpClientService.GetClient();
        var result = await httpClient.GetAsync("lists");
        if (!result.IsSuccessStatusCode)
        {
            Log.Error("Failed to fetch lists. {0}", result.StatusCode);
        }

        return await result.ReadListJsonAsync();
    }

    [McpServerTool, Description("Get list by name")]
    public async Task<string> FetchList(string listName)
    {
        using var httpClient = httpClientService.GetClient();
        var result = await httpClient.GetAsync("lists/" + ElasticEmailApi.Segment(listName));
        if (!result.IsSuccessStatusCode)
        {
            Log.Error(@"Failed to get list {0}. {1}", listName, result.StatusCode);
        }

        return await result.ReadDataJsonAsync();
    }

    [McpServerTool, Description("Get contacts from list by list name")]
    public async Task<string> FetchListContacts(string listName)
    {
        using var httpClient = httpClientService.GetClient();
        var result = await httpClient.GetAsync("lists/" + ElasticEmailApi.Segment(listName) + "/contacts");
        if (!result.IsSuccessStatusCode)
        {
            Log.Error(@"Failed to get list {0} contacts. {1}", listName, result.StatusCode);
        }

        return await result.ReadListJsonAsync();
    }

    [McpServerTool, Description("Add contacts to existing list")]
    public async Task<string> AddContactsToList(string listName, List<string> emails)
    {
        var payload = new
        {
            Emails = emails
        };

        using var content = mcpSerializationService.ToJsonContent(payload);
        using var httpClient = httpClientService.GetClient();
        var result = await httpClient.PostAsync("lists/" + ElasticEmailApi.Segment(listName) + "/contacts", content);
        if (!result.IsSuccessStatusCode)
        {
            Log.Error(@"Failed to add contacts to list. {0}", result.StatusCode);
        }

        return await result.ReadDataJsonAsync();
    }

    [McpServerTool, Description("Remove contacts from existing list. Provide rule or list of emails, never both in the same time.")]
    public async Task<bool> RemoveContactsFromList(string listName, List<string>? contacts, string? rule)
    {
        if (string.IsNullOrEmpty(rule))
        {
            rule = null;
        }

        if (string.IsNullOrEmpty(listName))
        {
            Log.Error("List name is empty");
            return false;
        }

        RemoveContactPayload payload = new()
        {
            Rule = rule,
            Emails = contacts
        };

        if (!payload.IsDataValid())
        {
            Log.Error("Not all required data provided or both rule and contacts provided.");
            return false;
        }

        // API v5 has separate operations for removing by address and by rule
        var path = "lists/" + ElasticEmailApi.Segment(listName) + "/contacts/remove";
        using var content = rule is null
            ? mcpSerializationService.ToJsonContent(new { Emails = contacts })
            : mcpSerializationService.ToJsonContent(new { Rule = rule });
        using var httpClient = httpClientService.GetClient();
        var result = await httpClient.PostAsync(rule is null ? path : path + "/by-rule", content);
        await result.EnsureApiSuccessAsync();

        return true;
    }

    [McpServerTool, Description("Create new list with provided contacts")]
    public async Task<string> CreateList(string listName, List<string> emails)
    {
        var payload = new
        {
            Name = listName,
            Emails = emails
        };

        using var content = mcpSerializationService.ToJsonContent(payload);
        using var httpClient = httpClientService.GetClient();
        var result = await httpClient.PostAsync("lists", content);
        if (!result.IsSuccessStatusCode)
        {
            Log.Error("Failed to add contacts to list. {0}", result.StatusCode);
        }

        return await result.ReadDataJsonAsync();
    }

    [McpServerTool, Description("Add new simple contact")]
    public async Task<bool> AddContact(string email, string? firstName = "", string? lastName = "")
    {
        if (string.IsNullOrEmpty(email))
        {
            Log.Error("Can't add contact. Email is empty.");
            return false;
        }

        try
        {
            var payload = new
            {
                Contacts = new List<ContactPayload>() { new ContactPayload() { Email = email, FirstName = firstName, LastName = lastName } }
            };
            using var content = mcpSerializationService.ToJsonContent(payload);
            using var httpClient = httpClientService.GetClient();
            var result = await httpClient.PostAsync("contacts", content);
            if (result.IsSuccessStatusCode) return true;
            Log.Error("Failed to add contact. {0}", result.StatusCode);
            await result.EnsureApiSuccessAsync();
            return false;
        }
        catch (Exception e)
        {
            Log.Error("Failed to add contact. {0}", e.Message);
            throw;
        }
    }

    [McpServerTool, Description("Delete contact. Provide rule or list of emails, never both in the same time.")]
    public async Task<bool> DeleteContacts(List<string>? contacts, string? rule)
    {
        if (string.IsNullOrEmpty(rule) || rule.Length == 0)
        {
            rule = null;
        }

        RemoveContactPayload payload = new()
        {
            Rule = rule,
            Emails = contacts
        };

        if (!payload.IsDataValid())
        {
            Log.Error("Not all required data to remove contacts from list is provided or both rule and contacts provided.");
            return false;
        }

        // API v5 has separate operations for deleting by address and by rule
        using var content = rule is null
            ? mcpSerializationService.ToJsonContent(new { Emails = contacts })
            : mcpSerializationService.ToJsonContent(new { Rule = rule });
        using var httpClient = httpClientService.GetClient();
        var result = await httpClient.PostAsync(rule is null ? "contacts/delete" : "contacts/delete/by-rule", content);
        await result.EnsureApiSuccessAsync();

        return true;
    }

    [McpServerTool, Description("Uploads/import contacts from file")]
    public async Task<string> UploadContacts(
        string fileName,
        string base64Content,
        string listName)
    {
        Log.Information("Post request created");

        if (!string.IsNullOrEmpty(listName) && !await ListExists(listName))
        {
            await CreateList(listName, new List<string>());
        }

        using var httpClient = httpClientService.GetClient();
        byte[] fileBytes = Convert.FromBase64String(base64Content);

        // API v5 takes the file's raw bytes as the whole body, its name in Content-Disposition, and the list as a query parameter
        using var byteContent = new ByteArrayContent(fileBytes);
        byteContent.Headers.ContentType = new MediaTypeHeaderValue(GetContentType(fileName));
        byteContent.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "\"" + fileName + "\"" };

        var path = "contacts/import";
        if (!string.IsNullOrEmpty(listName))
        {
            path += "?listName=" + Uri.EscapeDataString(listName);
        }

        var result = await httpClient.PostAsync(path, byteContent);
        if (result.StatusCode != HttpStatusCode.Accepted && !result.IsSuccessStatusCode)
        {
            Log.Error("Failed to import contact from file {0} to list {1}. {2}", fileName, listName, result.StatusCode);
            var error = ElasticEmailApiException.From(result, await result.Content.ReadAsStringAsync());
            return "Failed to import contact from file " + fileName + " to list " + listName + ". " + error.Message;
        }

        return "Success";
    }

    private async Task<bool> ListExists(string listName)
    {
        using var httpClient = httpClientService.GetClient();
        var result = await httpClient.GetAsync("lists/" + ElasticEmailApi.Segment(listName));
        if (result.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        await result.EnsureApiSuccessAsync();
        return true;
    }

    private static string GetContentType(string fileName)
    {
        if (string.IsNullOrEmpty(fileName))
            return "application/octet-stream";

        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        return extension switch
        {
            ".csv" => "text/csv",
            ".txt" => "text/plain",
            // the API reads a JSON body as a mistake, so a JSON file goes as octet-stream
            ".json" => "application/octet-stream",
            ".zip" => "application/zip",
            _ => "application/octet-stream"
        };
    }
}
