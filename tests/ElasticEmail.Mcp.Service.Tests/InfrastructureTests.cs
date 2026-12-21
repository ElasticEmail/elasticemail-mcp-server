using System.Net;
using ElasticEmail.Mcp.Service.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace ElasticEmail.Mcp.Service.Tests;

public class AuthorizationMiddlewareTests
{
    private static async Task<(int Status, bool NextCalled, FakeApiHandler Api)> Run(Action<FakeApiHandler> setup, string? apiKey = "key-1")
    {
        var api = new FakeApiHandler();
        setup(api);
        var nextCalled = false;
        var middleware = new AuthorizationMiddleware(_ => { nextCalled = true; return Task.CompletedTask; },
            new MemoryCache(new MemoryCacheOptions()),
            new HttpClient(api) { BaseAddress = new Uri(FakeHttpClientService.BaseUrl) });

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        if (apiKey is not null)
            context.Request.Headers["X-Auth-Token"] = apiKey;

        await middleware.InvokeAsync(context);
        return (context.Response.StatusCode, nextCalled, api);
    }

    [Fact]
    public async Task Valid_key_passes_and_is_checked_against_v5_statistics()
    {
        var (status, next, api) = await Run(a => a.ReturnsData("{\"Delivered\":0}"));

        Assert.True(next);
        Assert.Equal(200, status);
        var request = Assert.Single(api.Requests);
        Assert.Equal("/v5/statistics", request.Uri.AbsolutePath);
        Assert.StartsWith("?from=", request.Uri.Query);
        Assert.Equal("key-1", request.Message.Headers.GetValues("X-Auth-Token").Single());
    }

    [Fact]
    public async Task Key_without_the_access_level_is_still_a_valid_key()
    {
        var (_, next, _) = await Run(a => a.ReturnsProblem(HttpStatusCode.Forbidden, "forbidden", "The API key does not have the access level this operation requires."));

        Assert.True(next);
    }

    [Fact]
    public async Task Unauthenticated_key_gets_401()
    {
        var (status, next, _) = await Run(a => a.ReturnsProblem(HttpStatusCode.Unauthorized, "unauthenticated", "A valid, unexpired API key is required."));

        Assert.False(next);
        Assert.Equal(401, status);
    }

    [Fact]
    public async Task Missing_key_gets_401_without_calling_the_api()
    {
        var (status, next, api) = await Run(_ => { }, apiKey: null);

        Assert.False(next);
        Assert.Equal(401, status);
        Assert.Empty(api.Requests);
    }

    [Fact]
    public async Task Rate_limited_check_gets_503_not_401()
    {
        var (status, next, _) = await Run(a => a.ReturnsProblem(HttpStatusCode.TooManyRequests, "rate_limited", "Too many requests; wait before retrying.", afterSeconds: 5));

        Assert.False(next);
        Assert.Equal(503, status);
    }
}

public class ElasticEmailApiTests
{
    [Fact]
    public void Base_address_defaults_to_production_v5()
    {
        Assert.Equal("https://api.elasticemail.com/v5/", ElasticEmailApi.BaseAddress(new ConfigurationBuilder().Build()).ToString());
    }

    [Fact]
    public void Base_address_can_be_configured_and_gets_a_trailing_slash()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [ElasticEmailApi.BaseUrlSetting] = "http://localhost:8080/v5" })
            .Build();

        var address = ElasticEmailApi.BaseAddress(configuration);

        Assert.Equal("http://localhost:8080/v5/emails/transactional", new Uri(address, "emails/transactional").ToString());
    }

    [Fact]
    public async Task Retryable_problem_mentions_when_to_retry()
    {
        var api = new FakeApiHandler().ReturnsProblem(HttpStatusCode.TooManyRequests, "rate_limited", "Too many requests; wait before retrying.", afterSeconds: 7);
        using var client = new FakeHttpClientService(api).GetClient();
        var response = await client.GetAsync("lists");

        var error = await Assert.ThrowsAsync<ElasticEmailApiException>(() => response.ReadDataAsync());

        Assert.Equal("rate_limited", error.Code);
        Assert.Equal(7, error.RetryAfterSeconds);
        Assert.Equal("Elastic Email API error 429 rate_limited: Too many requests; wait before retrying. Retry after 7 seconds.", error.Message);
    }

    [Fact]
    public async Task Non_json_gateway_error_still_becomes_a_tool_error()
    {
        var api = new FakeApiHandler().Returns(HttpStatusCode.GatewayTimeout, "<html>504 Gateway Time-out</html>", "text/html");
        using var client = new FakeHttpClientService(api).GetClient();
        var response = await client.GetAsync("lists");

        var error = await Assert.ThrowsAsync<ElasticEmailApiException>(() => response.ReadListJsonAsync());

        Assert.Null(error.Code);
        Assert.Equal(504, error.Status);
        Assert.StartsWith("Elastic Email API error 504:", error.Message);
    }
}
