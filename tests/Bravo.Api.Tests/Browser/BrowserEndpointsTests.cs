using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Api.Problems;
using NSubstitute;
using Xunit;

namespace Bravo.Api.Tests.Browser;

public sealed class BrowserEndpointsTests
{
    private const string Route = "/browser/open";

    [Fact]
    public async Task OpenInBrowser_UrlOnATrustedSite_OpensItAndReturns204()
    {
        await using var api = await TestApi.StartAsync();
        var address = "https://docs.sqlbi.com/bravo/features/format-dax";

        using var response = await PostAsync(api, new JsonObject { ["address"] = address });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        api.BrowserLauncher.Received(1).Open(new Uri(address));
    }

    [Theory]
    [InlineData("https://attacker.test/")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    [InlineData("calc.exe")]
    [InlineData("")]
    public async Task OpenInBrowser_AnyOtherAddress_Returns400WithTheMemberAndOpensNothing(string address)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PostAsync(api, new JsonObject { ["address"] = address });

        var problem = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.ValidationFailed), problem.GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Array, problem.GetProperty("errors").GetProperty("address").ValueKind);
        api.BrowserLauncher.DidNotReceiveWithAnyArgs().Open(default!);
    }

    [Fact]
    public async Task OpenInBrowser_NoAddress_Returns400AndOpensNothing()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PostAsync(api, new JsonObject());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        api.BrowserLauncher.DidNotReceiveWithAnyArgs().Open(default!);
    }

    private static Task<HttpResponseMessage> PostAsync(TestApi api, JsonObject body)
    {
        return api.Client.PostAsJsonAsync(Route, body, TestContext.Current.CancellationToken);
    }
}
