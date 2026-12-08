using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Api.Tests;
using Bravo.Core.Errors;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.Tests.Network;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// Tests the executable with the system proxy. .NET reads the system proxy from the environment variables or
/// from the user's proxy settings in Windows when the process sends its first request, so a test can't set it
/// for an application in its own process. The application reads the update feed at a host name that only the
/// test proxy on the loopback address responds for. The test of the stored proxy credentials also starts the
/// executable, so that the application reads Windows Credential Manager as it does when a user runs it.
/// </summary>
/// <remarks>
/// The class belongs to the <see cref="ProcessNetworkDefaults"/> collection rather than to
/// <see cref="BravoExecutable.Collection"/>: two of its tests change the user's proxy settings, which the test
/// process reads too, so no other test may run meanwhile. The collection also runs one test at a time.
/// </remarks>
[Collection(nameof(ProcessNetworkDefaults))]
public sealed class BravoProcessNetworkTests : IDisposable
{
    private const string LatestReleaseRoute = "/releases/latest";
    private const string FeedAddress = "http://feed.bravo.test/currentversion.json";

    // The release is older than any development build, so the application doesn't play the Default Beep sound.
    private const string FeedDocument = """{"version":"1.0.9805.22885","download":"https://github.com/sql-bi/Bravo/releases/download/v1.0.14/Bravo.1.0.14.x64.msi","changelog":"https://github.com/sql-bi/Bravo/releases"}""";

    private const string RunnerOnlyReason =
        "It changes the user's proxy settings or Windows Credential Manager, so it runs only on a GitHub Actions runner.";

    private readonly TemporaryDirectory _appData = new();

    public void Dispose()
    {
        _appData.Dispose();
    }

    [Fact]
    public async Task GetLatestRelease_SystemProxyFromEnvironment_ReadsTheFeedThroughIt()
    {
        await using var proxy = new TestProxy { Body = FeedDocument };
        using var bravo = await BravoWithApi.StartAsync(_appData, proxy.Address);

        using var response = await bravo.Client.GetAsync(LatestReleaseRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(proxy.Requests, IsForTheFeed);
    }

    // The Windows credentials are never offered for Basic, which would send a password. The user is asked to
    // enter credentials instead.
    [Fact]
    public async Task GetLatestRelease_SystemProxyRequiresBasic_Returns409AndSendsNoCredentials()
    {
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""] };
        using var bravo = await BravoWithApi.StartAsync(_appData, proxy.Address);

        using var response = await bravo.Client.GetAsync(LatestReleaseRoute, TestContext.Current.CancellationToken);

        Assert.Equal(nameof(ErrorCode.ProxyAuthenticationRequired), await response.ReadProblemCodeAsync());
        Assert.All(proxy.Requests, request => Assert.Null(request.AuthorizationScheme));
    }

    // The test proxy sees only the first message of the Negotiate exchange, which contains no secret.
    [Fact]
    public async Task GetLatestRelease_SystemProxyRequiresNegotiate_AuthenticatesAsTheWindowsUser()
    {
        await using var proxy = new TestProxy { Challenges = ["Negotiate", "NTLM"] };
        using var bravo = await BravoWithApi.StartAsync(_appData, proxy.Address);

        using var response = await bravo.Client.GetAsync(LatestReleaseRoute, TestContext.Current.CancellationToken);

        Assert.Equal(nameof(ErrorCode.ProxyAuthenticationRequired), await response.ReadProblemCodeAsync());
        Assert.Contains(proxy.Requests, request => request.AuthorizationScheme == "Negotiate");
    }

    [Fact]
    public async Task GetLatestRelease_ProxyInInternetSettings_ReadsTheFeedThroughIt()
    {
        Assert.SkipUnless(IsGitHubActionsRunner(), RunnerOnlyReason);
        await using var proxy = new TestProxy { Body = FeedDocument };
        using var settings = InternetSettings.UseProxy(proxy.Address.Port);
        using var bravo = await BravoWithApi.StartAsync(_appData);

        using var response = await bravo.Client.GetAsync(LatestReleaseRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(proxy.Requests, IsForTheFeed);
    }

    // .NET tries the next proxy that a PAC script returns only if the handler uses its own system proxy object,
    // which is why the application never wraps that object.
    [Fact]
    public async Task GetLatestRelease_FirstProxyOfTheScriptDoesNotListen_UsesTheNextProxy()
    {
        Assert.SkipUnless(IsGitHubActionsRunner(), RunnerOnlyReason);
        await using var proxy = new TestProxy { Body = FeedDocument };
        var proxies = $"PROXY 127.0.0.1:{GetClosedPort()}; PROXY {proxy.Address.Authority}";
        var script = $$"""function FindProxyForURL(url, host) { return host == "feed.bravo.test" ? "{{proxies}}" : "DIRECT"; }""";
        await using var scriptServer = new TestProxy { Body = script, ContentType = "application/x-ns-proxy-autoconfig" };
        using var settings = InternetSettings.UseScript(new Uri(scriptServer.Address, "proxy.pac"));
        using var bravo = await BravoWithApi.StartAsync(_appData);

        using var response = await bravo.Client.GetAsync(LatestReleaseRoute, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(proxy.Requests, IsForTheFeed);
    }

    // The proxy server is the one in the settings file. cmdkey writes the credentials under the target name of a
    // development build. The application authenticates with them, and after it deletes them, it has none,
    // without a restart in between.
    [Fact]
    public async Task GetLatestRelease_StoredProxyCredentials_AreSentUntilDeleted()
    {
        Assert.SkipUnless(IsGitHubActionsRunner(), RunnerOnlyReason);
        const string UserName = "test-user";
        const string Password = "test-password";
        var accepted = new NetworkCredential(UserName, Password);
        await using var proxy = new TestProxy { Body = FeedDocument, Challenges = ["Basic realm=\"test\""], Accepts = accepted };
        ProxySettingsFile.Write(_appData, proxy.Address, useDefaultCredentials: false);
        try
        {
            CredentialCommand.Write(WindowsProxyCredentialStoreOptions.DevelopmentTargetName, UserName, Password);
            using var bravo = await BravoWithApi.StartAsync(_appData);

            using var authenticated = await bravo.Client.GetAsync(LatestReleaseRoute, TestContext.Current.CancellationToken);
            using var deleted = await bravo.Client.DeleteAsync("/network/proxy-credentials", TestContext.Current.CancellationToken);
            using var rejected = await bravo.Client.GetAsync(LatestReleaseRoute, TestContext.Current.CancellationToken);

            var problem = await authenticated.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(authenticated.StatusCode == HttpStatusCode.OK, $"{authenticated.StatusCode}: {problem}");
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.Equal(nameof(ErrorCode.ProxyAuthenticationRequired), await rejected.ReadProblemCodeAsync());
        }
        finally
        {
            CredentialCommand.Delete(WindowsProxyCredentialStoreOptions.DevelopmentTargetName);
        }
    }

    private static bool IsGitHubActionsRunner()
    {
        return Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
    }

    private static bool IsForTheFeed(TestProxyRequest request)
    {
        return request.Target.StartsWith(FeedAddress, StringComparison.Ordinal);
    }

    // A port on the loopback address that nothing listens on. A connection to it fails after about two seconds.
    private static int GetClosedPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        return port;
    }

    /// <summary>
    /// The running executable, started with the test update feed, and a client for its API. The application
    /// writes the API address and token to a connection file in the test's data directory.
    /// </summary>
    private sealed class BravoWithApi : IDisposable
    {
        private readonly Process _process;

        private BravoWithApi(Process process, HttpClient client)
        {
            _process = process;
            Client = client;
        }

        public HttpClient Client { get; }

        /// <param name="appData">The test's data directory.</param>
        /// <param name="systemProxy">
        /// The proxy to set in the <c>HTTP_PROXY</c> environment variable of the process. .NET reads it before
        /// the user's proxy settings in Windows. If <see langword="null"/>, the application uses those settings.
        /// </param>
        public static async Task<BravoWithApi> StartAsync(TemporaryDirectory appData, Uri? systemProxy = null)
        {
            // The application creates the WebView2 control, so the data directory takes longer to delete.
            appData.WaitForWebView2ToExit = true;
            var connectionFile = appData.Combine("connection.json");
            var startInfo = BravoExecutable.CreateStartInfo(
                appData.Path,
                $"--dev-update-feed={FeedAddress}",
                $"--dev-connection-file={connectionFile}");
            if (systemProxy is not null)
            {
                startInfo.Environment["HTTP_PROXY"] = systemProxy.AbsoluteUri;
            }

            var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Bravo didn't start.");
            try
            {
                // The application writes the file after the host has started.
                await BravoExecutable.WaitForStartAsync(process, () => File.Exists(connectionFile), "write the connection file");

                return new BravoWithApi(process, await ConnectAsync(connectionFile));
            }
            catch
            {
                BravoExecutable.Kill(process);
                process.Dispose();
                throw;
            }
        }

        // Other tests cover how the application closes, so the process is killed.
        public void Dispose()
        {
            Client.Dispose();
            BravoExecutable.Kill(_process);
            _process.Dispose();
        }

        private static async Task<HttpClient> ConnectAsync(string connectionFile)
        {
            var text = await File.ReadAllTextAsync(connectionFile, TestContext.Current.CancellationToken);
            using var connection = JsonDocument.Parse(text);
            var address = connection.RootElement.GetProperty("address").GetString();
            var token = connection.RootElement.GetProperty("token").GetString();
            Assert.NotNull(address);

            // Bypass the proxy so that requests go straight to the API socket, regardless of the machine's proxy
            // settings.
            var client = new HttpClient(new SocketsHttpHandler { UseProxy = false }, disposeHandler: true)
            {
                BaseAddress = new Uri(address),
            };
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            return client;
        }
    }
}
