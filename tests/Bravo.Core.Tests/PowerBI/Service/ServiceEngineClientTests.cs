using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Settings;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

/// <summary>
/// Tests the real client without the Power BI service: the address of <see cref="s_model"/> can't exist.
/// </summary>
public sealed class ServiceEngineClientTests : IDisposable
{
    private const string Email = "user@contoso.com";

    private static readonly ServiceSemanticModelDetails s_model = new(
        "1",
        "Sales",
        "Finance",
        ServiceMetadataAccess.Granted,
        new Uri("https://api.example.invalid"));

    private readonly FakeServiceAuthenticator _authenticator = new();
    private readonly ServiceEngineClient _client = new(new ApplicationSession());
    private readonly TemporaryFolder _folder = new();
    private readonly FakeServiceHandler _handler = new();
    private readonly HttpClient _httpClient;
    private readonly ServiceSignInManager _signInManager;

    public ServiceEngineClientTests()
    {
        _httpClient = new HttpClient(_handler);
        var dataFolder = new DataFolder(_folder.Path);
        _signInManager = new ServiceSignInManager(
            _authenticator,
            new ServiceClient(_httpClient, ApplicationPolicies.None),
            new ServiceAccountFile(dataFolder, new NullServiceAccountProtector()),
            new UserSettingsFile(dataFolder),
            ApplicationPolicies.None);
    }

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _httpClient.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task GetTables_NeverPutsTokenInError()
    {
        using var operation = await StartOperationAsync();

        var tables = await _client.GetTablesAsync(s_model, operation, CancellationToken);

        // The connection string contains the token, and the page shows the exception.
        AssertHasNoToken(tables.Error);
    }

    [Fact]
    public async Task GetTables_ReturnsTokenError()
    {
        using var operation = await StartOperationAsync();
        _authenticator.SilentError = ServiceErrors.SignInRequired;

        var tables = await _client.GetTablesAsync(s_model, operation, CancellationToken);

        Assert.Equal(ServiceErrors.SignInRequired, tables.Error);
        Assert.Equal(ServiceErrors.SignInRequired, operation.TokenError);
    }

    [Fact]
    public async Task GetTables_StopsWhenCanceled()
    {
        using var operation = await StartOperationAsync();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(CancellationToken);
        var tables = _client.GetTablesAsync(s_model, operation, cancellation.Token);

        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => tables);
    }

    [Fact]
    public async Task GetVpaxContent_NeverPutsTokenInError()
    {
        using var operation = await StartOperationAsync();

        var content = await _client.GetVpaxContentAsync(s_model, operation, CancellationToken);

        AssertHasNoToken(content.Error);
    }

    private static void AssertHasNoToken(Error? error)
    {
        Assert.NotNull(error?.Exception);
        Assert.DoesNotContain(FakeServiceAuthenticator.GetAccessToken(Email), error.Exception.ToString());
    }

    private async Task<ServiceOperation> StartOperationAsync()
    {
        await _signInManager.SignInAsync(Email, "GlobalCloud", CancellationToken);

        return (await _signInManager.StartOperationAsync(CancellationToken)).Value;
    }
}
