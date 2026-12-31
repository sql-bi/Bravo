using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.AnalysisServices;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Settings;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceSemanticModelProviderTests : IDisposable
{
    private const string Email = "user@contoso.com";

    private readonly FakeServiceAuthenticator _authenticator = new();
    private readonly FakeServiceEngineClient _engineClient = new();
    private readonly TemporaryFolder _folder = new();
    private readonly FakeServiceHandler _handler = new();
    private readonly HttpClient _httpClient;
    private readonly ServiceSemanticModelProvider _provider;
    private readonly AnalysisServicesModelProvider _serverModelProvider =
        new(new FakeAnalysisServicesEngineClient(), new ApplicationSession());
    private readonly ServiceSignInManager _signInManager;

    public ServiceSemanticModelProviderTests()
    {
        _httpClient = new HttpClient(_handler);
        var client = new ServiceClient(_httpClient, ApplicationPolicies.None);
        var dataFolder = new DataFolder(_folder.Path);
        _signInManager = new ServiceSignInManager(
            _authenticator,
            client,
            new ServiceAccountFile(dataFolder, new NullServiceAccountProtector()),
            new UserSettingsFile(dataFolder),
            ApplicationPolicies.None);
        _provider = new ServiceSemanticModelProvider(_signInManager, client, _engineClient, _serverModelProvider);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _httpClient.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task FindServerModel_AddsModelThatNoLongerNeedsAccount()
    {
        await SignInAsync();
        _handler.SemanticModels =
        [
            new("1", "Sales"),
            new("2", "Legacy") { OnPremConnectionString = "Data Source=server" },
        ];

        var model = await _provider.FindServerModelAsync("2", CancellationToken);
        var signOut = await _signInManager.SignOutAsync(CancellationToken);
        var content = await _serverModelProvider.GetContentAsync("2", CancellationToken);

        Assert.Equal("Legacy", model.Value.Name);
        Assert.StartsWith("Data Source=server;", model.Value.ConnectionString);
        Assert.True(signOut.IsSuccess);
        Assert.True(content.IsSuccess);
    }

    [Theory]
    // The service itself hosts this one.
    [InlineData("1")]
    [InlineData("2")]
    public async Task FindServerModel_ReturnsNotFoundForOtherModel(string id)
    {
        await SignInAsync();
        _handler.SemanticModels = [new("1", "Sales")];

        var model = await _provider.FindServerModelAsync(id, CancellationToken);

        Assert.Equal(ServiceErrors.SemanticModelNotFound(), model.Error);
    }

    [Theory]
    [InlineData("myorg")]
    [InlineData(FakeServiceAuthenticator.TenantId)]
    public async Task FindSemanticModel_ReturnsModelWithName(string organization)
    {
        await SignInAsync();
        _handler.SemanticModels =
        [
            new("1", "Sales"),
            new("2", "Budget"),
            new("3", "Budget") { WorkspaceName = "Marketing" },
        ];

        var model = await FindAsync(organization, "Budget");

        Assert.Equal("2", model.Value.Id);
    }

    [Fact]
    public async Task FindSemanticModel_NeverChoosesBetweenEqualNames()
    {
        await SignInAsync();
        _handler.SemanticModels = [new("1", "Sales"), new("2", "Sales")];

        var model = await FindAsync("myorg", "Sales");
        var modelWithId = await FindAsync("myorg", "Sales-2");

        Assert.Equal(ServiceErrors.SemanticModelNameNotUnique, model.Error);
        Assert.Equal("2", modelWithId.Value.Id);
    }

    [Fact]
    public async Task FindSemanticModel_ReportsUnknownName()
    {
        await SignInAsync();

        var model = await FindAsync("myorg", "Unknown");

        Assert.Equal("power-bi/service/semantic-model-not-found", model.Error?.Code);
    }

    /// <summary>
    /// The user's own organization has a semantic model with the same name, which isn't the one to open.
    /// </summary>
    [Fact]
    public async Task FindSemanticModel_RejectsOtherOrganization()
    {
        await SignInAsync();

        var model = await FindAsync("fabrikam.com", "Sales");

        Assert.Equal(ServiceErrors.OtherOrganization, model.Error);
    }

    [Fact]
    public async Task FindSemanticModel_RequiresSignIn()
    {
        var model = await FindAsync("fabrikam.com", "Sales");

        Assert.Equal(ServiceErrors.SignInRequired, model.Error);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task GetSemanticModels_RequiresSignIn()
    {
        var models = await _provider.GetSemanticModelsAsync(CancellationToken);
        var content = await _provider.GetContentAsync("1", CancellationToken);

        Assert.Equal(ServiceErrors.SignInRequired, models.Error);
        Assert.Equal(ServiceErrors.SignInRequired, content.Error);
        Assert.Empty(_handler.Requests);
    }

    [Fact]
    public async Task GetSemanticModels_RenewsRefusedTokenOnce()
    {
        await SignInAsync();
        var calls = 0;
        _handler.SemanticModelList = () => ++calls == 1
            ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
            : FakeServiceHandler.CreateResponse(Array.Empty<object>());

        var models = await _provider.GetSemanticModelsAsync(CancellationToken);

        Assert.Empty(models.Value);
        Assert.Equal([false, true], _authenticator.SilentRequests.Select(request => request.ForceRefresh));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, 2)]
    [InlineData(HttpStatusCode.Forbidden, 1)]
    public async Task GetSemanticModels_ReportsDeniedAccess(HttpStatusCode statusCode, int requestCount)
    {
        await SignInAsync();
        var calls = 0;
        _handler.SemanticModelList = () =>
        {
            calls++;

            return new HttpResponseMessage(statusCode);
        };

        var models = await _provider.GetSemanticModelsAsync(CancellationToken);

        Assert.Equal("power-bi/service/access-denied", models.Error?.Code);
        Assert.Equal(requestCount, calls);
        // The session goes on. Otherwise, the page would ask the user to sign in after every refusal.
        Assert.True((await _signInManager.GetSessionAsync(CancellationToken))?.IsSignedIn);
    }

    [Fact]
    public async Task GetSemanticModels_RequiresSignInIfTokenCannotBeRenewed()
    {
        await SignInAsync();
        _authenticator.SilentError = ServiceErrors.SignInRequired;

        var models = await _provider.GetSemanticModelsAsync(CancellationToken);

        Assert.Equal(ServiceErrors.SignInRequired, models.Error);
    }

    [Fact]
    public async Task GetContent_ReturnsModel()
    {
        await SignInAsync();
        _handler.SemanticModels = [new("1", "Renamed")];

        var content = await _provider.GetContentAsync("1", CancellationToken);

        Assert.Equal("Renamed", content.Value.Name);
        Assert.Equal(ServiceMetadataAccess.Granted, content.Value.MetadataAccess);
        Assert.Equal(["Sales"], content.Value.Model?.Tables.Select(table => table.Name));
        Assert.Empty(content.Value.Tables);
        var call = Assert.Single(_engineClient.Calls);
        Assert.Equal("GetVpaxContentAsync", call.Method);
        Assert.Equal("1", call.Model.Id);
    }

    [Fact]
    public async Task GetContent_ReturnsOnlyTablesWithoutAccessToDefinition()
    {
        await SignInAsync();
        _handler.SemanticModels = [new("1", "Sales") { CapacitySkuTier = "SharedOnPremium" }];

        var content = await _provider.GetContentAsync("1", CancellationToken);

        Assert.Equal(ServiceMetadataAccess.XmlaNotSupported, content.Value.MetadataAccess);
        Assert.Null(content.Value.Model);
        Assert.Null(content.Value.XmlaError);
        Assert.Equal(["Sales", "Date", "Empty"], content.Value.Tables.Select(table => table.Name));
        Assert.Equal("GetTablesAsync", Assert.Single(_engineClient.Calls).Method);
    }

    [Theory]
    [InlineData(true, "XmlaDisabled")]
    [InlineData(false, "XmlaRefused")]
    public async Task GetContent_ReturnsOnlyTablesAfterXmlaError(bool isDisabled, string metadataAccess)
    {
        await SignInAsync();
        var exception = new InvalidOperationException("The cause.");
        var xmlaError = isDisabled ? ServiceErrors.XmlaDisabled(exception) : ServiceErrors.XmlaRefused(exception);
        _engineClient.VpaxContent = xmlaError;

        var content = await _provider.GetContentAsync(_handler.SemanticModels[0].Id, CancellationToken);

        Assert.Equal(metadataAccess, content.Value.MetadataAccess.ToString());
        Assert.Equal(xmlaError, content.Value.XmlaError);
        Assert.Equal(3, content.Value.Tables.Count);
        Assert.Equal(["GetVpaxContentAsync", "GetTablesAsync"], _engineClient.Calls.Select(call => call.Method));
    }

    [Fact]
    public async Task GetContent_ReturnsReasonOfFailure()
    {
        await SignInAsync();
        var error = ServiceErrors.ReadFailed(new IOException("The connection was lost."));
        _engineClient.VpaxContent = error;
        _engineClient.TableList = error;

        var model = await _provider.GetContentAsync(_handler.SemanticModels[0].Id, CancellationToken);
        var tables = await _provider.GetContentAsync(_handler.SemanticModels[1].Id, CancellationToken);
        var deleted = await _provider.GetContentAsync("3", CancellationToken);

        Assert.Equal(error, model.Error);
        Assert.Equal(error, tables.Error);
        Assert.Equal("power-bi/service/semantic-model-not-found", deleted.Error?.Code);
        // Only the errors of the XMLA endpoint say anything about what the user can read, so there's no second call.
        Assert.Equal(["GetVpaxContentAsync", "GetTablesAsync"], _engineClient.Calls.Select(call => call.Method));
    }

    [Fact]
    public async Task GetContent_PreventsSignOutUntilItEnds()
    {
        await SignInAsync();
        _engineClient.IsWorking = true;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        var content = _provider.GetContentAsync(_handler.SemanticModels[0].Id, cancellation.Token);
        await _engineClient.Started.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken);

        var refused = await _signInManager.SignOutAsync(CancellationToken);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => content);
        var accepted = await _signInManager.SignOutAsync(CancellationToken);

        Assert.Equal(ServiceErrors.OperationInProgress, refused.Error);
        Assert.True(accepted.IsSuccess);
    }

    [Fact]
    public async Task GetFileName_ReplacesInvalidCharacters()
    {
        await SignInAsync();
        _handler.SemanticModels = [new("1", "Sales: 2024/25")];

        var fileName = await _provider.GetFileNameAsync("1", CancellationToken);

        Assert.Equal("Sales_ 2024_25", fileName.Value);
    }

    [Fact]
    public async Task GetFileName_RequiresSignIn()
    {
        var fileName = await _provider.GetFileNameAsync("1", CancellationToken);

        Assert.Equal(ServiceErrors.SignInRequired, fileName.Error);
    }

    [Fact]
    public async Task GetVpaxContent_IncludesStatistics()
    {
        await SignInAsync();

        var content = await _provider.GetVpaxContentAsync(_handler.SemanticModels[0].Id, CancellationToken);

        Assert.Same(_engineClient.VpaxContent.Value.DaxModel, content.Value.DaxModel);
        Assert.Equal("GetVpaxContentWithStatisticsAsync", Assert.Single(_engineClient.Calls).Method);
    }

    [Theory]
    [InlineData(0, "Granted")]
    [InlineData(1, "XmlaNotSupported")]
    public async Task ReadTables_UsesAccessOfUser(int index, string metadataAccess)
    {
        await SignInAsync();

        var names = await ReadTableNamesAsync(_handler.SemanticModels[index].Id);

        Assert.Equal(["Sales"], names.Value);
        Assert.Equal(metadataAccess, Assert.Single(_engineClient.Calls).Model.MetadataAccess.ToString());
    }

    [Fact]
    public async Task ReadTables_NeedsNoAccessToDefinition()
    {
        await SignInAsync();
        _engineClient.VpaxContent = ServiceErrors.XmlaRefused();

        var names = await ReadTableNamesAsync(_handler.SemanticModels[0].Id);

        Assert.Equal(["Sales"], names.Value);
        Assert.Equal(
            [ServiceMetadataAccess.Granted, ServiceMetadataAccess.XmlaRefused],
            _engineClient.Calls.Select(call => call.Model.MetadataAccess));
    }

    [Fact]
    public async Task ReadTables_PreventsSignOutUntilItEnds()
    {
        await SignInAsync();
        _engineClient.SlowTables = ["Sales"];
        var id = _handler.SemanticModels[0].Id;
        var reading = _provider.ReadTablesAsync<string>(id, ReadSales, CancellationToken);
        await _engineClient.TableReadStarted.WaitAsync(TimeSpan.FromSeconds(10), CancellationToken);

        var refused = await _signInManager.SignOutAsync(CancellationToken);
        _engineClient.SlowTables = [];
        await reading;
        var accepted = await _signInManager.SignOutAsync(CancellationToken);

        Assert.Equal(ServiceErrors.OperationInProgress, refused.Error);
        Assert.True(accepted.IsSuccess);

        static Result<string> ReadSales(TableReader reader)
        {
            var result = reader.ReadTable("Sales", maxRowCount: null, _ => 0);

            return result.IsSuccess ? "Sales" : result.Error;
        }
    }

    [Fact]
    public async Task UpdateModel_ChangesModel()
    {
        await SignInAsync();

        var name = await _provider.UpdateModelAsync<string>(
            _handler.SemanticModels[0].Id,
            model => model.Tables["Sales"].Measures["Total Amount"].Expression = "1",
            CancellationToken);

        Assert.Equal("1", name.Value);
        Assert.Equal("1", _engineClient.Measures["Total Amount"].Expression);
    }

    private Task<Result<string[]>> ReadTableNamesAsync(string id)
    {
        return _provider.ReadTablesAsync<string[]>(id, tables => tables.TableNames.ToArray(), CancellationToken);
    }

    private Task<Result<ServiceSemanticModel>> FindAsync(string organization, string name)
    {
        return _provider.FindSemanticModelAsync(
            new ServiceSemanticModelName(organization, "Finance", name),
            CancellationToken);
    }

    private async Task SignInAsync()
    {
        var session = await _signInManager.SignInAsync(Email, "GlobalCloud", CancellationToken);
        Assert.True(session.IsSuccess);
    }
}
