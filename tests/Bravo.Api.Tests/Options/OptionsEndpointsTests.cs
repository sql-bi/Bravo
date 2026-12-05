using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Api.Problems;
using Bravo.Core.Errors;
using Xunit;

namespace Bravo.Api.Tests.Options;

public sealed class OptionsEndpointsTests
{
    private const string Route = "/options";

    private const string Defaults = """
        {
          "theme": "Auto",
          "telemetryEnabled": true,
          "customTemplatesEnabled": true,
          "updateCheckEnabled": true,
          "useSystemBrowserForAuthentication": false,
          "diagnosticLevel": "None",
          "proxy": { "type": "System", "useDefaultCredentials": true, "bypassOnLocal": true }
        }
        """;

    private const string Changed = """
        {
          "theme": "Dark",
          "telemetryEnabled": false,
          "customTemplatesEnabled": false,
          "updateCheckEnabled": false,
          "useSystemBrowserForAuthentication": true,
          "diagnosticLevel": "Verbose",
          "proxy": {
            "type": "Custom",
            "useDefaultCredentials": false,
            "address": "proxy.example:8080",
            "bypassOnLocal": false,
            "bypassList": "^intranet\\.;\\.local$"
          },
          "customOptions": { "sidebarCollapsed": true, "sizes": { "main": [70, 30] }, "locale": "it" }
        }
        """;

    [Fact]
    public async Task GetOptions_NothingSavedYet_ReturnsTheDefaultsWithoutTheMembersThatHaveNoValue()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        JsonAssert.Equal(Defaults, await response.ReadJsonAsync());
    }

    [Fact]
    public async Task UpdateOptions_EveryOptionChanged_ReturnsTheOptionsAsSaved()
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PutAsync(api, JsonNode.Parse(Changed)!);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal(Changed, await response.ReadJsonAsync());
    }

    [Fact]
    public async Task GetOptions_AfterAnUpdate_ReturnsWhatTheUpdateSent()
    {
        await using var api = await TestApi.StartAsync();
        using var update = await PutAsync(api, JsonNode.Parse(Changed)!);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        JsonAssert.Equal(Changed, await response.ReadJsonAsync());
    }

    [Theory]
    [InlineData("address")]
    [InlineData("bypassList")]
    public async Task UpdateOptions_ProxyTextIsWhiteSpace_OmitsTheMember(string member)
    {
        await using var api = await TestApi.StartAsync();
        var body = JsonNode.Parse(Changed)!;
        body["proxy"]![member] = "  ";

        using var response = await PutAsync(api, body);

        var proxy = (await response.ReadJsonAsync()).GetProperty("proxy");
        Assert.False(proxy.TryGetProperty(member, out _));
    }

    [Theory]
    [InlineData("address")]
    [InlineData("bypassList")]
    public async Task UpdateOptions_OptionalMemberIsNull_OmitsTheMember(string member)
    {
        await using var api = await TestApi.StartAsync();
        var body = JsonNode.Parse(Changed)!;
        body["proxy"]![member] = null;

        using var response = await PutAsync(api, body);

        var proxy = (await response.ReadJsonAsync()).GetProperty("proxy");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(proxy.TryGetProperty(member, out _));
    }

    [Theory]
    [InlineData("address", "http://exa mple")]
    [InlineData("address", "ftp://proxy.contoso.com")]
    [InlineData("bypassList", "intranet;(unclosed")]
    public async Task UpdateOptions_ProxyTextIsNotValid_Returns400WithTheMember(string member, string value)
    {
        await using var api = await TestApi.StartAsync();
        var body = JsonNode.Parse(Changed)!;
        body["proxy"]![member] = value;

        using var response = await PutAsync(api, body);

        var problem = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.ValidationFailed), problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty($"proxy.{member}", out _), problem.GetRawText());
    }

    [Fact]
    public async Task UpdateOptions_OptionsAreNotValid_LeavesTheOptionsUnchanged()
    {
        await using var api = await TestApi.StartAsync();
        var body = JsonNode.Parse(Changed)!;
        body["proxy"]!["bypassList"] = "(unclosed";
        using var update = await PutAsync(api, body);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        JsonAssert.Equal(Defaults, await response.ReadJsonAsync());
    }

    [Fact]
    public async Task UpdateOptions_SaveFails_Returns409WithTheSettingsSaveFailedCode()
    {
        await using var api = await TestApi.StartAsync();
        api.Settings.SaveFails = true;

        using var response = await PutAsync(api, JsonNode.Parse(Changed)!);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(nameof(ErrorCode.SettingsSaveFailed), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task UpdateOptions_SaveFails_LeavesTheOptionsUnchanged()
    {
        await using var api = await TestApi.StartAsync();
        api.Settings.SaveFails = true;
        using var update = await PutAsync(api, JsonNode.Parse(Changed)!);

        using var response = await api.Client.GetAsync(Route, TestContext.Current.CancellationToken);

        JsonAssert.Equal(Defaults, await response.ReadJsonAsync());
    }

    [Fact]
    public async Task UpdateOptions_EnumSentAsANumber_Returns400InvalidRequest()
    {
        await using var api = await TestApi.StartAsync();
        var body = JsonNode.Parse(Changed)!;
        body["theme"] = 2;

        using var response = await PutAsync(api, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.InvalidRequest), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task UpdateOptions_BooleanSentAsAString_Returns400()
    {
        await using var api = await TestApi.StartAsync();
        var body = JsonNode.Parse(Changed)!;
        body["telemetryEnabled"] = "true";

        using var response = await PutAsync(api, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("theme")]
    [InlineData("telemetryEnabled")]
    [InlineData("proxy")]
    public async Task UpdateOptions_RequiredMemberIsMissing_Returns400InvalidRequest(string member)
    {
        await using var api = await TestApi.StartAsync();
        var body = JsonNode.Parse(Changed)!.AsObject();
        body.Remove(member);

        using var response = await PutAsync(api, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(nameof(ApiProblemCode.InvalidRequest), await response.ReadProblemCodeAsync());
    }

    [Fact]
    public async Task UpdateOptions_RequiredMemberIsNull_Returns400()
    {
        await using var api = await TestApi.StartAsync();
        var body = JsonNode.Parse(Changed)!;
        body["proxy"] = null;

        using var response = await PutAsync(api, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    // A newer web UI can send an option that this host doesn't have.
    [Fact]
    public async Task UpdateOptions_UnknownMember_IsIgnored()
    {
        await using var api = await TestApi.StartAsync();
        var body = JsonNode.Parse(Changed)!;
        body["addedByANewerWebUI"] = true;

        using var response = await PutAsync(api, body);

        JsonAssert.Equal(Changed, await response.ReadJsonAsync());
    }

    private static Task<HttpResponseMessage> PutAsync(TestApi api, JsonNode body)
    {
        return api.Client.PutAsJsonAsync(Route, body, TestContext.Current.CancellationToken);
    }
}
