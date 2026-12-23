using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Security;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.Policies;

public sealed class PoliciesApiTests
{
    private static readonly string[] s_names =
    [
        "telemetryEnabled",
        "updateCheckEnabled",
        "useSystemBrowserForAuthentication",
        "customTemplatesEnabled",
    ];

    [Fact]
    public async Task GetSettings_ReturnsPoliciesNextToSettings()
    {
        var policies = new ApplicationPolicies
        {
            TelemetryEnabled = false,
            UseSystemBrowserForAuthentication = true,
        };
        await using var fixture = await BravoHostFixture.StartAsync(new FakePolicyReader(policies));

        var response = await fixture.Client.GetFromJsonAsync<JsonObject>(
            "/api/settings",
            TestContext.Current.CancellationToken);

        Assert.NotNull(response);
        Assert.Equal(
            """{"telemetryEnabled":false,"useSystemBrowserForAuthentication":true}""",
            response["policies"]!.ToJsonString());
        Assert.True((bool?)response["settings"]!["telemetryEnabled"]);
        Assert.False((bool?)response["settings"]!["useSystemBrowserForAuthentication"]);
    }

    [Fact]
    public async Task GetSettings_ReturnsProblemIfPoliciesCannotBeRead()
    {
        var error = PolicyException.ReadFailed("the registry", new SecurityException("Access is denied."));
        var policyReader = new FakePolicyReader(error);
        await using var fixture = await BravoHostFixture.StartAsync(policyReader);

        // The second request is what the page sends if the user reloads it.
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            using var response = await fixture.Client.GetAsync(
                "/api/settings",
                TestContext.Current.CancellationToken);

            var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
            Assert.Equal("https://docs.sqlbi.com/bravo/problems/policies/read-failed", problem.Type);
            Assert.Equal("The group policies can't be read.", problem.Title);
            Assert.Equal("Access is denied.", problem.Detail);
            var exception = Assert.IsType<JsonElement>(problem.Extensions["exception"]);
            Assert.Contains("the registry", exception.GetProperty("message").GetString());
        }

        Assert.Equal(1, policyReader.ReadCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveSettings_KeepsChoicesOfUserUnderPolicies(bool policy)
    {
        await using var fixture = await BravoHostFixture.StartAsync(FakePolicyReader.WithAllPolicies(policy));
        var choices = s_names.ToDictionary(name => name, _ => !policy);
        await File.WriteAllTextAsync(
            fixture.SettingsPath,
            JsonSerializer.Serialize(choices),
            TestContext.Current.CancellationToken);

        var settings = await SaveSettingsAsReceivedAsync(fixture);

        Assert.All(s_names, name => Assert.Equal(!policy, (bool?)settings[name]));
    }

    [Fact]
    public async Task SaveSettings_DoesNotTakePolicyForUserWhoNeverChose()
    {
        await using var fixture = await BravoHostFixture.StartAsync(FakePolicyReader.WithAllPolicies(false));

        var settings = await SaveSettingsAsReceivedAsync(fixture);

        Assert.True((bool?)settings["telemetryEnabled"]);
    }

    /// <summary>
    /// Sends back the settings that the host returned, as the page does when any option changes, and returns the
    /// content of the settings file.
    /// </summary>
    private static async Task<JsonObject> SaveSettingsAsReceivedAsync(BravoHostFixture fixture)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var received = await fixture.Client.GetFromJsonAsync<JsonObject>("/api/settings", cancellationToken);

        using var response = await fixture.Client.PutAsJsonAsync(
            "/api/settings",
            received!["settings"],
            cancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        return JsonNode.Parse(await File.ReadAllTextAsync(fixture.SettingsPath, cancellationToken))!.AsObject();
    }
}
