using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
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
        _provider = new ServiceSemanticModelProvider(_signInManager, client, _engineClient);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _httpClient.Dispose();
        _folder.Dispose();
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
        _engineClient.Tables = error;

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

    private async Task SignInAsync()
    {
        var session = await _signInManager.SignInAsync(Email, "GlobalCloud", CancellationToken);
        Assert.True(session.IsSuccess);
    }
}
