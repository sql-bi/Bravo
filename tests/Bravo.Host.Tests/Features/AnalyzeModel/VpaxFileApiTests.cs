using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Files;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Vpax;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Host.Tests.Features.AnalyzeModel;

public sealed class VpaxFileApiTests : IAsyncLifetime
{
    private const string FilesPath = "/api/power-bi/desktop/reports/1000-50000/vpax-files";
    private const string SemanticModelFilesPath =
        "/api/power-bi/service/semantic-models/11111111-0000-0000-0000-000000000000/vpax-files";

    private static readonly DesktopInstance s_sales = new(100, 1000, 50000, "Sales [Read-Only] - Power BI Desktop");

    private readonly FakeDesktopEngineClient _engineClient = new();
    private readonly FakeFilePicker _filePicker = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeDesktopInstanceDiscovery _instanceDiscovery = new(s_sales);
    private readonly string _path;
    private BravoHostFixture _fixture = null!;

    public VpaxFileApiTests()
    {
        _path = Path.Combine(_folder.Path, "Sales.vpax");
    }

    public async ValueTask InitializeAsync()
    {
        _fixture = await BravoHostFixture.StartAsync(
            instanceDiscovery: _instanceDiscovery,
            engineClient: _engineClient,
            filePicker: _filePicker,
            serviceAuthenticator: new FakeServiceAuthenticator());
    }

    public async ValueTask DisposeAsync()
    {
        await _fixture.DisposeAsync();
        _folder.Dispose();
    }

    [Fact]
    public async Task PickFile_SuggestsNameOfReport()
    {
        var file = await PickFileAsync(_path);

        Assert.Equal(["id"], file.Select(member => member.Key));
        Assert.Equal([FileType.Vpax, FileType.ObfuscatedVpax], _filePicker.FileTypes);
        Assert.Equal("Sales", _filePicker.SuggestedName);
        Assert.False(File.Exists(_path));
    }

    [Fact]
    public async Task PickFile_RefusesNameThatAlreadyHasDictionary()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "Sales.ovpax.dict"), "");

        await PickFileAsync(_path);

        var result = _filePicker.Validate!(Path.Combine(_folder.Path, "Sales.ovpax"));
        Assert.Equal("vpax/dictionary-exists", result.Error?.Code);
    }

    [Fact]
    public async Task PickFile_ReturnsNoContentWhenUserCancels()
    {
        _filePicker.Close(null);

        using var response = await PostAsync($"{FilesPath}/pick");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task PickFile_ShowsNoDialogForClosedReport()
    {
        _instanceDiscovery.Instances = [];

        using var response = await PostAsync($"{FilesPath}/pick");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/report-closed", problem.Type);
        Assert.Equal(0, _filePicker.Count);
    }

    [Fact]
    public async Task SaveFile_WritesFileThatUserPicked()
    {
        var file = await PickFileAsync(_path);

        using var response = await PostAsync(GetSavePath(file));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        using var stream = File.OpenRead(_path);
        Assert.Equal("Sales", Assert.Single(VpaxFile.Read(stream).Value.Tables).Name);
    }

    [Fact]
    public async Task SaveFile_WritesObfuscatedFileWithItsDictionary()
    {
        var path = Path.Combine(_folder.Path, "Sales.ovpax");
        var file = await PickFileAsync(path);

        using var response = await PostAsync(GetSavePath(file));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([path, $"{path}.dict"], Directory.GetFileSystemEntries(_folder.Path).Order());
        using var stream = File.OpenRead(path);
        Assert.NotEqual("Sales", Assert.Single(VpaxFile.Read(stream).Value.Tables).Name);
    }

    [Fact]
    public async Task SaveFile_LeavesNoDictionaryWhenReadFails()
    {
        _engineClient.VpaxContent = DesktopReportErrors.ReadFailed(new InvalidOperationException("The cause"));
        var file = await PickFileAsync(Path.Combine(_folder.Path, "Sales.ovpax"));

        using var response = await PostAsync(GetSavePath(file));

        await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Empty(Directory.GetFileSystemEntries(_folder.Path));
    }

    [Fact]
    public async Task SaveFile_KeepsOldFileWhenReadFails()
    {
        File.WriteAllText(_path, "The old file");
        var cause = new InvalidOperationException("Column 'Amount' has an error.");
        _engineClient.VpaxContent = DesktopReportErrors.ReadFailed(cause);
        var file = await PickFileAsync(_path);

        using var response = await PostAsync(GetSavePath(file));

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/desktop/read-failed", problem.Type);
        Assert.Equal("Column 'Amount' has an error.", problem.Detail);
        Assert.Equal("The old file", File.ReadAllText(_path));
    }

    [Fact]
    public async Task SaveFile_ReturnsProblemForFileThatCannotBeWritten()
    {
        var file = await PickFileAsync(Path.Combine(_folder.Path, "Missing", "Sales.vpax"));

        using var response = await PostAsync(GetSavePath(file));

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/vpax/save-failed", problem.Type);
        Assert.NotNull(problem.Detail);
    }

    [Theory]
    [InlineData("Sales.vpax")]
    [InlineData("Sales.ovpax")]
    public async Task SaveFile_LeavesOnlyOldFileWhenRequestIsAborted(string fileName)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var path = Path.Combine(_folder.Path, fileName);
        File.WriteAllText(path, "The old file");
        _engineClient.IsReadingStatistics = true;
        var file = await PickFileAsync(path);
        using var requestCancellation = new CancellationTokenSource();
        var response = _fixture.Client.PostAsync(GetSavePath(file), content: null, requestCancellation.Token);
        await _engineClient.VpaxExtractionStarted.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await requestCancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => response);
        await _engineClient.VpaxExtractionCanceled.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        Assert.Equal([path], Directory.GetFileSystemEntries(_folder.Path));
        Assert.Equal("The old file", File.ReadAllText(path));
    }

    [Fact]
    public async Task SaveFile_ReturnsNotFoundForFileThatUserDidNotPick()
    {
        using var response = await PostAsync($"{FilesPath}/{Guid.NewGuid()}/save");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.False(_engineClient.VpaxExtractionStarted.IsCompleted);
    }

    [Fact]
    public async Task SaveFile_NeverReplacesFileThatUserPickedToOpen()
    {
        var path = Path.Combine(_folder.Path, "Sales.pbix");
        File.WriteAllText(path, "The report");
        _filePicker.Close(path);
        using var pickResponse = await PostAsync("/api/power-bi/desktop/files/pick");
        var file = await pickResponse.ReadJsonAsync();

        using var response = await PostAsync(GetSavePath(file));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("The report", File.ReadAllText(path));
    }

    [Fact]
    public async Task SaveFile_WritesFileOnlyOnce()
    {
        var file = await PickFileAsync(_path);

        using var response = await PostAsync(GetSavePath(file));
        using var secondResponse = await PostAsync(GetSavePath(file));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, secondResponse.StatusCode);
    }

    [Fact]
    public async Task SaveFile_SavesSemanticModel()
    {
        await _fixture.SignInAsync();
        var file = await PickFileAsync(_path, SemanticModelFilesPath);

        using var response = await PostAsync(GetSavePath(file, SemanticModelFilesPath));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Sales", _filePicker.SuggestedName);
        using var stream = File.OpenRead(_path);
        Assert.Equal("Sales", Assert.Single(VpaxFile.Read(stream).Value.Tables).Name);
    }

    [Fact]
    public async Task PickFile_ShowsNoDialogBeforeSignIn()
    {
        using var response = await PostAsync($"{SemanticModelFilesPath}/pick");

        var problem = await response.ReadProblemAsync(HttpStatusCode.BadRequest);
        Assert.Equal("https://docs.sqlbi.com/bravo/problems/power-bi/service/sign-in-required", problem.Type);
        Assert.Equal(0, _filePicker.Count);
    }

    private static string GetSavePath(JsonObject file, string filesPath = FilesPath)
    {
        return $"{filesPath}/{file["id"]}/save";
    }

    private Task<HttpResponseMessage> PostAsync(string path)
    {
        return _fixture.Client.PostAsync(path, content: null, TestContext.Current.CancellationToken);
    }

    private async Task<JsonObject> PickFileAsync(string path, string filesPath = FilesPath)
    {
        _filePicker.Close(path);
        using var response = await PostAsync($"{filesPath}/pick");

        return await response.ReadJsonAsync();
    }
}
