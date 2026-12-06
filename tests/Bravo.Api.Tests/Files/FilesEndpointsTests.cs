using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using NSubstitute;
using Xunit;

namespace Bravo.Api.Tests.Files;

public sealed class FilesEndpointsTests
{
    private const string Route = "/files/choose";

    [Fact]
    public async Task ChooseFile_UserChoosesAFile_ReturnsItsPath()
    {
        await using var api = await TestApi.StartAsync();
        api.FilePicker.PickAsync(FileType.PowerBIDesktopFile, Arg.Any<CancellationToken>()).Returns(@"C:\Reports\Sales.pbix");

        using var response = await PostAsync(api, new JsonObject { ["type"] = "PowerBIDesktopFile" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal("""{ "path": "C:\\Reports\\Sales.pbix" }""", await response.ReadJsonAsync());
    }

    [Fact]
    public async Task ChooseFile_UserCancels_ReturnsNoPath()
    {
        await using var api = await TestApi.StartAsync();
        api.FilePicker.PickAsync(Arg.Any<FileType>(), Arg.Any<CancellationToken>()).Returns((string?)null);

        using var response = await PostAsync(api, new JsonObject { ["type"] = "PowerBIDesktopFile" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonAssert.Equal("{}", await response.ReadJsonAsync());
    }

    [Theory]
    [InlineData("\"Spreadsheet\"")]
    [InlineData("1")]
    public async Task ChooseFile_TypeThatIsNotAMemberName_Returns400AndShowsNoDialog(string type)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PostAsync(api, new JsonObject { ["type"] = JsonNode.Parse(type) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await api.FilePicker.DidNotReceiveWithAnyArgs().PickAsync(default, TestContext.Current.CancellationToken);
    }

    private static Task<HttpResponseMessage> PostAsync(TestApi api, JsonObject body)
    {
        return api.Client.PostAsJsonAsync(Route, body, TestContext.Current.CancellationToken);
    }
}
