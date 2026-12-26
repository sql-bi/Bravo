using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.PowerBI.Desktop;

public sealed class DesktopFileApiTests(BravoHostFixture fixture)
{
    private const string PickPath = "/api/power-bi/desktop/files/pick";

    private readonly BravoHostFixture _fixture = fixture;

    [Theory]
    [InlineData(PickPath)]
    [InlineData("/api/power-bi/desktop/files/7b1c3f0a-3a54-4d1e-9a55-0f4a8f5c2d11/open")]
    public async Task Post_RequiresApiKey(string path)
    {
        using var response = await PostAsync(_fixture.AnonymousClient, path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PickFile_ReturnsNoContentWhenUserCancels()
    {
        using var response = await PostAsync(_fixture.Client, PickPath);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task PickFile_ReturnsOnlyIdOfFile()
    {
        var filePicker = new FakeFilePicker();
        await using var fixture = await BravoHostFixture.StartAsync(filePicker: filePicker);

        var file = await PickFileAsync(fixture, filePicker);

        Assert.Equal(["id"], file.Select(member => member.Key));
        Assert.Equal(FileType.Pbix, filePicker.FileType);
    }

    [Fact]
    public async Task OpenFile_ReturnsReport()
    {
        var launcher = new FakeDesktopLauncher(new DesktopLaunch(ProcessId: 100));

        using var response = await OpenFileAsync(launcher, new DesktopInstance(100, 1000, 50000, "Sales"));
        var report = await response.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken);

        Assert.Equal("Sales.pbix", launcher.Path);
        var expected = JsonNode.Parse("""{ "id": "1000-50000", "name": "Sales", "isLoading": false }""");
        Assert.True(JsonNode.DeepEquals(expected, report), report?.ToJsonString());
    }

    [Fact]
    public async Task OpenFile_ReturnsProblem()
    {
        using var response = await OpenFileAsync(new FakeDesktopLauncher(DesktopReportErrors.NotInstalled));

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/not-installed", problem.Type);
    }

    [Fact]
    public async Task OpenFile_ReturnsNotFoundForFileThatUserDidNotPick()
    {
        var path = $"/api/power-bi/desktop/files/{Guid.NewGuid()}/open";
        var launcher = new FakeDesktopLauncher(DesktopReportErrors.NotInstalled);
        await using var fixture = await BravoHostFixture.StartAsync(launcher: launcher);

        using var response = await PostAsync(fixture.Client, path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(launcher.Path);
    }

    [Fact]
    public async Task OpenFile_OpensFileOnlyOnce()
    {
        var filePicker = new FakeFilePicker();
        await using var fixture = await BravoHostFixture.StartAsync(filePicker: filePicker);
        var file = await PickFileAsync(fixture, filePicker);
        var path = $"/api/power-bi/desktop/files/{file["id"]}/open";

        using var response = await PostAsync(fixture.Client, path);
        using var secondResponse = await PostAsync(fixture.Client, path);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, secondResponse.StatusCode);
    }

    private static async Task<HttpResponseMessage> OpenFileAsync(
        FakeDesktopLauncher launcher,
        params DesktopInstance[] instances)
    {
        var filePicker = new FakeFilePicker();
        await using var fixture = await BravoHostFixture.StartAsync(
            instanceDiscovery: new FakeDesktopInstanceDiscovery(instances),
            filePicker: filePicker,
            launcher: launcher);
        var file = await PickFileAsync(fixture, filePicker);

        return await PostAsync(fixture.Client, $"/api/power-bi/desktop/files/{file["id"]}/open");
    }

    private static async Task<JsonObject> PickFileAsync(BravoHostFixture fixture, FakeFilePicker filePicker)
    {
        filePicker.Close("Sales.pbix");
        using var response = await PostAsync(fixture.Client, PickPath);
        var file = await response.Content.ReadFromJsonAsync<JsonObject>(TestContext.Current.CancellationToken);

        return file!;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string path)
    {
        return client.PostAsync(path, content: null, TestContext.Current.CancellationToken);
    }
}
