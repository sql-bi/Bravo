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
    public async Task ChooseFile_UserThatChoosesAFile_AnswersItsPath()
    {
        await using var api = await TestApi.StartAsync();
        var path = @"C:\Reports\Sales.pbix";
        api.FileChooser.ChooseAsync(FileType.PowerBIDesktopFile, Arg.Any<CancellationToken>()).Returns(path);

        using var response = await PostAsync(api, new JsonObject { ["type"] = "PowerBIDesktopFile" });

        var result = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(path, result.GetProperty("path").GetString());
    }

    [Fact]
    public async Task ChooseFile_UserThatCancels_AnswersWithoutAPath()
    {
        await using var api = await TestApi.StartAsync();
        api.FileChooser.ChooseAsync(Arg.Any<FileType>(), Arg.Any<CancellationToken>()).Returns((string?)null);

        using var response = await PostAsync(api, new JsonObject { ["type"] = "PowerBIDesktopFile" });

        var result = await response.ReadJsonAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{}", result.GetRawText());
    }

    [Theory]
    [InlineData("\"Spreadsheet\"")]
    [InlineData("1")]
    public async Task ChooseFile_TypeThatIsNotAMemberName_IsAnswered400AndShowsNoDialog(string type)
    {
        await using var api = await TestApi.StartAsync();

        using var response = await PostAsync(api, new JsonObject { ["type"] = JsonNode.Parse(type) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await api.FileChooser.DidNotReceiveWithAnyArgs().ChooseAsync(default, TestContext.Current.CancellationToken);
    }

    private static Task<HttpResponseMessage> PostAsync(TestApi api, JsonObject body)
    {
        return api.Client.PostAsJsonAsync(Route, body, TestContext.Current.CancellationToken);
    }
}
