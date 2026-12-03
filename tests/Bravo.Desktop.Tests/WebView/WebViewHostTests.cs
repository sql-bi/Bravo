using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using Bravo.Api.Diagnostics;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Development;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Telemetry;
using Bravo.Desktop.Tests.Hosting;
using Bravo.Desktop.Tests.SingleInstance;
using Bravo.Desktop.WebView;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.SingleInstance;
using Bravo.Platform.Windows.Tests;
using Bravo.Platform.Windows.Tests.Network;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Web.WebView2.Core;
using NSubstitute;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// Tests <see cref="WebViewHost"/> with the real WebView2, in a window on a thread with a message loop, on a test
/// page. The API is that of the host as the application builds it, on a real socket.
/// </summary>
public sealed class WebViewHostTests : IAsyncLifetime
{
    private const string PrefersDarkScript = "matchMedia('(prefers-color-scheme: dark)').matches";

    // The page sends a POST request to its telemetry ingestion endpoint, as the Application Insights SDK does, and
    // reports the outcome of the request in the document title.
    private const string PostToIngestionScript = """
        fetch("https://ingestion.bravo.test/v2/track", { method: "POST", body: "[]" })
          .then(response => "status " + response.status, () => "failed")
          .then(result => { document.title = "ingestion:" + JSON.stringify({ result }); });
        """;

    private const int SequentialConnections = 20;

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

    // A host name that no server has: only a test proxy responds for it.
    private static readonly Uri s_ingestion = new("https://ingestion.bravo.test/");

    private readonly OwnedInstance _instance = new();
    private readonly TemporaryFolder _dataFolder = new();
    private readonly WebViewTestSite _site = new();
    private readonly WebViewTestWindow _window = new();
    private readonly WebApplication _host;
    private readonly RequestLog _requests;
    private WebViewHost _webView;
    private CoreWebView2Controller? _holder;

    public WebViewHostTests()
    {
        var identity = BuildIdentity.Development("1.1.0");
        _host = DesktopHost.Build(identity, _dataFolder.AsDataFolder(), DevelopmentOptions.None, ApplicationPolicies.None, _instance.Ownership, new SingleInstanceOptions(), _dataFolder.Log, TelemetrySession.Start());
        _requests = new RequestLog(_host.Services.GetRequiredService<DiagnosticListener>());

        _webView = CreateWebView(_site.Options);
    }

    public async ValueTask InitializeAsync()
    {
        await _host.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _window.InvokeAsync(_ => CloseAsync(_webView));
        await ReleaseDataFolderAsync();
        await _window.DisposeAsync();
        _requests.Dispose();
        await _host.DisposeAsync();
        _instance.Dispose();
        _site.Dispose();
        _dataFolder.Dispose();
    }

    [Fact]
    public async Task Start_Page_IsServedFromTheContentFolderUnderTheOriginOfThePage()
    {
        await StartAndReadReportAsync();

        var source = await _window.InvokeAsync(_ => Task.FromResult(_webView.Engine!.Source));
        Assert.Equal("https://bravo.invalid/index.html", source);
    }

    [Fact]
    public async Task Start_Engine_IsRecordedWithTheVersionOfItsRuntimeUnderATrace()
    {
        await StartAndReadReportAsync();

        var version = await _window.InvokeAsync(_ => Task.FromResult(_webView.Engine!.Environment.BrowserVersionString));
        var record = Assert.Single(WebViewHostRecords());
        Assert.Contains(version, record.Message, StringComparison.Ordinal);
        Assert.NotNull(record.TraceId);
    }

    [Fact]
    public async Task Start_Page_FindsTheAddressAndTheTokenOfTheApiBeforeItsOwnScriptRuns()
    {
        var report = await StartAndReadReportAsync();

        var address = _host.Services.GetRequiredService<IApiAddressProvider>().GetAddress();
        var connection = report.GetProperty("connection");
        Assert.Equal(address.GetLeftPart(UriPartial.Authority), connection.GetProperty("address").GetString());
        Assert.Equal(_host.Services.GetRequiredService<ApiToken>().Value, connection.GetProperty("token").GetString());
    }

    [Fact]
    public async Task Start_PageThatTriesToReplaceTheConnection_KeepsTheOneOfTheHost()
    {
        var report = await StartAndReadReportAsync();

        Assert.True(report.GetProperty("unchanged").GetBoolean());
    }

    [Fact]
    public async Task Start_DocumentOfAnotherOrigin_DoesNotFindTheConnection()
    {
        var report = await StartAndReadReportAsync();

        Assert.Equal("undefined in null", report.GetProperty("otherOrigin").GetString());
    }

    [Fact]
    public async Task Start_PageThatCallsTheApiWithTheToken_IsAnsweredThroughAPreflightRequest()
    {
        var report = await StartAndReadReportAsync();

        await AssertTheApiAnsweredAsync(report);
        Assert.Equal(["OPTIONS /options", "GET /options"], _requests.Requests);
    }

    [Fact]
    public async Task Start_Settings_TurnOffWhatThePageDoesNotUse()
    {
        await StartAndReadReportAsync();

        var settings = await _window.InvokeAsync(_ => Task.FromResult(_webView.Engine!.Settings));
        var enabled = await _window.InvokeAsync(_ => Task.FromResult(new[]
        {
            settings.AreHostObjectsAllowed,
            settings.IsWebMessageEnabled,
            settings.AreDefaultScriptDialogsEnabled,
            settings.AreDefaultContextMenusEnabled,
            settings.AreBrowserAcceleratorKeysEnabled,
            settings.AreDevToolsEnabled,
            settings.IsStatusBarEnabled,
            settings.IsPasswordAutosaveEnabled,
            settings.IsGeneralAutofillEnabled,
            settings.IsPinchZoomEnabled,
            settings.IsSwipeNavigationEnabled,
            settings.IsReputationCheckingRequired,
        }));
        Assert.All(enabled, Assert.False);
    }

    [Fact]
    public async Task Navigate_OutsideTheOriginOfThePage_IsCancelledAndThePageStays()
    {
        await StartAndReadReportAsync();

        var (isSuccess, status, source) = await _window.InvokeAsync(async _ =>
        {
            var engine = _webView.Engine!;
            var completed = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>();
            engine.NavigationCompleted += (_, e) => completed.TrySetResult(e);
            engine.Navigate("https://example.com/");
            var result = await completed.Task.WaitAsync(s_timeout);
            return (result.IsSuccess, result.WebErrorStatus, engine.Source);
        });

        Assert.False(isSuccess);
        Assert.Equal(CoreWebView2WebErrorStatus.OperationCanceled, status);
        Assert.Equal("https://bravo.invalid/index.html", source);
    }

    [Fact]
    public async Task OpenWindow_FromThePage_OpensNoWindow()
    {
        await StartAndReadReportAsync();

        var opened = await _window.InvokeAsync(_ =>
            _webView.Engine!.ExecuteScriptAsync("String(window.open('https://example.com/'))"));

        Assert.Equal("\"null\"", opened);
    }

    // The page requests the notifications permission, which the web UI never uses, and reports in the document
    // title the result of the request and the state of the permission afterwards. If the application did not
    // answer the permission request, WebView2 would prompt the user and the page would wait.
    [Fact]
    public async Task Page_ThatAsksForAPermissionItDoesNotUse_IsDeniedAndTheAnswerIsNotKept()
    {
        await StartAndReadReportAsync();

        var permission = await RunInPageAsync("permission:", """
            (async () => {
              const answer = await Notification.requestPermission();
              const after = (await navigator.permissions.query({ name: "notifications" })).state;
              document.title = "permission:" + JSON.stringify({ answer, after });
            })();
            """);

        Assert.Equal("denied", permission.GetProperty("answer").GetString());
        Assert.Equal("prompt", permission.GetProperty("after").GetString());
    }

    // The machine that runs the tests uses one of the two color modes. The test runs with both themes, so one of
    // the two runs sets WebView2 to the color scheme that the system does not use.
    [Theory]
    [InlineData(Theme.Dark, "true")]
    [InlineData(Theme.Light, "false")]
    public async Task Start_ThemeOfTheUser_IsTheColorSchemeThatThePageIsTold(Theme theme, string prefersDark)
    {
        await _window.InvokeAsync(_ => _webView.ApplyTheme(theme, Color.Black));

        await StartAndReadReportAsync();

        var answer = await _window.InvokeAsync(_ => _webView.Engine!.ExecuteScriptAsync(PrefersDarkScript));
        Assert.Equal(prefersDark, answer);
    }

    // The page listens for the change event of the color scheme media query, as the web UI does, and reports the
    // new value in the document title.
    [Fact]
    public async Task ApplyTheme_AfterThePageHasLoaded_TellsThePageTheNewColorScheme()
    {
        await _window.InvokeAsync(_ => _webView.ApplyTheme(Theme.Light, Color.White));
        await StartAndReadReportAsync();

        var change = await RunInPageAsync(
            "scheme:",
            """
            matchMedia("(prefers-color-scheme: dark)").addEventListener("change", event => {
              document.title = "scheme:" + JSON.stringify({ dark: event.matches });
            });
            """,
            () => _webView.ApplyTheme(Theme.Dark, Color.Black));

        Assert.True(change.GetProperty("dark").GetBoolean());
    }

    [Fact]
    public async Task RenderProcessThatExits_IsFollowedByAReloadOfThePage()
    {
        await StartAndReadReportAsync();

        var reloaded = WaitForReportAsync((_, report) => report.GetProperty("loads").GetInt32() == 2);
        await _window.InvokeAsync(form =>
        {
            // The DevTools Protocol method Page.crash terminates the render process as a crash does. The call gets
            // no response.
            _ = _webView.Engine!.CallDevToolsProtocolMethodAsync("Page.crash", "{}");
        });

        var report = await reloaded;
        await AssertTheApiAnsweredAsync(report);
        var records = WebViewHostRecords().Skip(1).Select(record => (record.Level, record.EventId)).ToList();

        // First the log record of the process failure, then the log record of the recovery.
        Assert.Equal([(LogRecordLevel.Warning, 2), (LogRecordLevel.Information, 3)], records);
    }

    [Fact]
    public async Task BrowserProcessThatExits_IsFollowedByANewControlWithThePage()
    {
        await StartAndReadReportAsync();
        var first = await _window.InvokeAsync(_ => Task.FromResult(_webView.Engine!));

        var recreated = WaitForReportAsync((engine, _) => !ReferenceEquals(engine, first));
        var browserProcessId = await _window.InvokeAsync(_ => Task.FromResult((int)first.BrowserProcessId));
        using (var browser = Process.GetProcessById(browserProcessId))
        {
            browser.Kill();
        }

        var report = await recreated;
        await AssertTheApiAnsweredAsync(report);
    }

    // Requests to the API on the loopback address do not go through the proxy: the page reached the API, and the
    // proxy received no request for it.
    [Fact]
    public async Task Page_ProxyServerOfTheUser_TakesTheRequestsToTheEndpointOfTheTelemetry()
    {
        await using var proxy = new TestProxy();
        UseProxy(proxy, new CredentialCache());
        var report = await StartAndReadReportAsync();

        await RunInPageAsync("ingestion:", PostToIngestionScript);

        await AssertTheApiAnsweredAsync(report);
        Assert.Equal("CONNECT", IngestionRequests(proxy).First().Method);
        Assert.DoesNotContain(proxy.Requests, request => request.Target.Contains("127.0.0.1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Page_ProxyServerThatAsksForBasicCredentials_IsGivenTheOnesThatTheUserEntered()
    {
        var credentials = new NetworkCredential("test-user", "test-password");
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""], Accepts = credentials };
        UseProxy(proxy, credentials);
        await StartAndReadReportAsync();

        await RunInPageAsync("ingestion:", PostToIngestionScript);

        Assert.Contains(IngestionRequests(proxy), request => request.AuthorizationScheme == "Basic");
        Assert.DoesNotContain(WebViewHostRecords(), record => record.EventId == 5);
    }

    // The authentication dialog of WebView2 would keep the request pending until the user answered it. Instead,
    // the request fails at once.
    [Fact]
    public async Task Page_ProxyServerThatAsksForCredentialsThatTheUserDidNotEnter_IsRefusedWithoutAWindowAndSaysSo()
    {
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""] };
        UseProxy(proxy, new CredentialCache());
        await StartAndReadReportAsync();

        var posted = await RunInPageAsync("ingestion:", PostToIngestionScript);

        Assert.Equal("failed", posted.GetProperty("result").GetString());
        Assert.All(IngestionRequests(proxy), request => Assert.Null(request.AuthorizationScheme));
        var record = Assert.Single(WebViewHostRecords(), record => record.EventId == 5);
        Assert.Equal(LogRecordLevel.Warning, record.Level);
        Assert.Contains("127.0.0.1", record.Message, StringComparison.Ordinal);
    }

    // WebViewHost turns off the random client ports of Chromium, which make some connections to the loopback address
    // fail (WebViewHost.DisableTcpPortRandomization). The page opens one connection after the other to the same
    // server. With random ports, a client port is almost never 1 to 16 above the previous one. Without them, most
    // are: the ports grow by one, or by a few more when other processes open connections in between.
    [Fact]
    public async Task Page_SuccessiveConnectionsToTheLoopbackAddress_TakeClientPortsInSequence()
    {
        await using var server = new ClientPortServer();
        await StartAndReadReportAsync();

        var result = await RunInPageAsync("connections:", ConnectSequentiallyScript(server.Address));

        var ports = server.ClientPorts;
        var steps = ports.Zip(ports.Skip(1), (previous, next) => next - previous);
        var increments = steps.Count(step => step is > 0 and <= 16);
        var message = $"The client ports: {string.Join(", ", ports)}. The page: {result}.";
        Assert.True(increments >= SequentialConnections / 2, message);
    }

    // The browser process of an earlier run, started with another proxy, still holds the user data folder.
    // WebViewHost creates the WebView2 again after that process has exited.
    [Fact]
    public async Task Start_DataFolderHeldByABrowserProcessWithOtherArguments_CreatesTheWebViewOnceItIsReleased()
    {
        var time = new FakeTimeProvider();
        var logger = new RecordingLogger<WebViewHost>();
        _webView.Dispose();
        _webView = CreateWebView(_site.Options, timeProvider: time, logger: logger);
        await HoldDataFolderAsync();

        var report = WaitForReportAsync((_, _) => true);
        await _window.InvokeAsync(form => _webView.Start(form));
        await logger.WaitForEntryAsync(6).WaitAsync(s_timeout, TestContext.Current.CancellationToken);
        await ReleaseDataFolderAsync();

        // The release ran on the UI thread of the WebView2 after the log record was written, so the wait had
        // already started.
        time.Advance(TimeSpan.FromSeconds(1));

        await AssertTheApiAnsweredAsync(await report, logger.Entries.Select(entry => $"{entry.Level} {entry.Id.Id}"));
        Assert.Equal([6, 1], logger.Entries.Select(entry => entry.Id.Id));
    }

    [Fact]
    public async Task Start_ContentFolderWithoutThePage_EndsWithTheCodeOfAMissingUserInterface()
    {
        using var site = new WebViewTestSite(withPage: false);
        using var webView = CreateWebView(site.Options);

        var ended = await StartUntilEndedAsync(webView);

        Assert.Equal(WebViewFailure.ContentMissing, ended.Failure);
        Assert.Equal(ExitCode.UserInterfaceMissing, ended.ExitCode);
        var record = Assert.Single(WebViewHostRecords());
        Assert.Equal((LogRecordLevel.Error, 4), (record.Level, record.EventId));
    }

    // The user data folder is still held when the wait is over, so the WebView2 cannot be created. A WebView2
    // exception that ends the application counts as an unhandled exception.
    [Fact]
    public async Task Start_DataFolderHeldPastTheWait_EndsAndSendsTheExceptionToTheTelemetry()
    {
        // Every reading of the clock advances it by a minute, so the wait is over at the first failure.
        var time = new FakeTimeProvider { AutoAdvanceAmount = TimeSpan.FromMinutes(1) };
        var telemetry = Substitute.For<IExceptionTelemetry>();
        using var webView = CreateWebView(_site.Options, timeProvider: time, telemetry: telemetry);
        await HoldDataFolderAsync();

        var ended = await StartUntilEndedAsync(webView);

        Assert.Equal(WebViewFailure.StartFailed, ended.Failure);

        // HRESULT_FROM_WIN32(ERROR_INVALID_STATE): the folder is still in use.
        Assert.Equal(unchecked((int)0x8007139F), Assert.IsType<COMException>(ended.Error).HResult);
        telemetry.Received(1).Track(ended.Error);
    }

    // The page sends SequentialConnections requests to the server, each after the response to the previous one,
    // and reports how many failed in the document title.
    private static string ConnectSequentiallyScript(Uri server)
    {
        return $$"""
            (async () => {
              let failed = 0;
              for (let i = 0; i < {{SequentialConnections}}; i++) {
                try { await fetch("{{server}}" + i, { cache: "no-store" }); } catch { failed++; }
              }
              document.title = "connections:" + JSON.stringify({ failed });
            })();
            """;
    }

    // Creates the WebViewHost as the application does, with the folders of the test in place of those of the
    // installation.
    private WebViewHost CreateWebView(
        WebViewOptions options,
        WebViewProxy? proxy = null,
        TimeProvider? timeProvider = null,
        IExceptionTelemetry? telemetry = null,
        ILogger<WebViewHost>? logger = null)
    {
        var services = _host.Services;

        return new WebViewHost(
            options,
            services.GetRequiredService<IApiAddressProvider>(),
            services.GetRequiredService<ApiToken>(),
            proxy ?? services.GetRequiredService<WebViewProxy>(),
            services.GetRequiredService<WebViewFailurePolicy>(),
            timeProvider ?? TimeProvider.System,
            telemetry ?? services.GetRequiredService<IExceptionTelemetry>(),
            logger ?? services.GetRequiredService<ILogger<WebViewHost>>());
    }

    // Configures a custom proxy, used for the telemetry ingestion endpoint that the page calls, with the
    // credentials that the user stored. It replaces the WebViewHost of the test, which has not started yet.
    private void UseProxy(TestProxy proxy, ICredentials credentials)
    {
        var settings = new ProxySettings { Type = ProxyType.Custom, Address = proxy.Address.Authority };
        _webView.Dispose();
        _webView = CreateWebView(_site.Options, new WebViewProxy(ProxySelection.For(settings), credentials, s_ingestion));
    }

    // The requests that the proxy received for the telemetry ingestion endpoint. WebView2 may also send requests
    // of its own through the proxy.
    private static List<TestProxyRequest> IngestionRequests(TestProxy proxy)
    {
        return [.. proxy.Requests.Where(request => request.Target.StartsWith(s_ingestion.Host + ":", StringComparison.Ordinal))];
    }

    private IEnumerable<LogRecord> WebViewHostRecords()
    {
        return _dataFolder.Log.Buffer.Read(after: 0).Records.Where(record => record.Category == typeof(WebViewHost).FullName);
    }

    // Disposes the WebViewHost and waits until WebView2 raises BrowserProcessExited: the browser process has then
    // exited and released the user data folder, so the folder of the test can be deleted.
    private static async Task<bool> CloseAsync(WebViewHost webView)
    {
        var environment = webView.Engine?.Environment;
        if (environment is null)
        {
            webView.Dispose();
            return false;
        }

        await CloseUntilExitedAsync(environment, webView.Dispose);
        return true;
    }

    // Starts a browser process with other browser arguments, like the process of an earlier run with another
    // proxy. It holds the user data folder of the test until the test releases it, or until the test ends.
    private async Task HoldDataFolderAsync()
    {
        _holder = await _window.InvokeAsync(async form =>
        {
            var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = "--no-proxy-server" };
            var environment = await CoreWebView2Environment.CreateAsync(null, _site.Options.UserDataFolder, options);
            return await environment.CreateCoreWebView2ControllerAsync(form.Handle);
        });
    }

    private async Task ReleaseDataFolderAsync()
    {
        if (_holder is not { } holder)
        {
            return;
        }

        _holder = null;
        _ = await _window.InvokeAsync(async _ =>
        {
            await CloseUntilExitedAsync(holder.CoreWebView2.Environment, holder.Close);
            return true;
        });
    }

    // Closes the object that keeps a browser process alive, and waits until the process has exited and released
    // the user data folder.
    private static async Task CloseUntilExitedAsync(CoreWebView2Environment environment, Action close)
    {
        var exited = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        environment.BrowserProcessExited += (_, _) => exited.TrySetResult();
        close();
        await exited.Task.WaitAsync(s_timeout);
    }

    // Asserts that the page called the API and got a response. If it did not, the failure message lists the
    // requests that the host received and how it responded, the log records of WebViewHost and the version of the
    // WebView2 Runtime: they show whether WebView2 or the host blocked the call.
    private async Task AssertTheApiAnsweredAsync(JsonElement report, IEnumerable<string>? webViewRecords = null)
    {
        var options = report.GetProperty("options").GetString();
        if (options == "status 200")
        {
            return;
        }

        var runtime = await _window.InvokeAsync(_ => Task.FromResult(_webView.Engine?.Environment.BrowserVersionString));
        var records = webViewRecords ?? WebViewHostRecords().Select(record => $"{record.Level} {record.EventId}: {record.Message}");
        Assert.Fail($"""
            The call of the page to the API: {options}.
            Requests that the host began: [{string.Join(", ", _requests.Requests)}]; answered: [{string.Join(", ", _requests.Answers)}].
            The runtime of the engine: {runtime ?? "none"}. The records of the webview: [{string.Join("; ", records)}].
            """);
    }

    // Starts the WebViewHost, waits for the Ended event that a failure raises, then disposes the WebViewHost.
    private Task<WebViewEndedEventArgs> StartUntilEndedAsync(WebViewHost webView)
    {
        return _window.InvokeAsync(async form =>
        {
            var completion = new TaskCompletionSource<WebViewEndedEventArgs>();
            webView.Ended += (_, e) => completion.TrySetResult(e);
            webView.Start(form);
            var result = await completion.Task.WaitAsync(s_timeout);
            webView.Dispose();
            return result;
        });
    }

    private async Task<JsonElement> StartAndReadReportAsync()
    {
        var report = WaitForReportAsync((_, _) => true);
        await _window.InvokeAsync(form => _webView.Start(form));
        return await report;
    }

    // Runs a script in the page and waits for its result, which the script writes to the document title when it
    // has finished, as JSON after a prefix. afterScript runs after the script has been executed: it can trigger
    // what the script waits for.
    private Task<JsonElement> RunInPageAsync(string prefix, string script, Action? afterScript = null)
    {
        return _window.InvokeAsync(async form =>
        {
            var engine = _webView.Engine!;
            var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnTitleChanged(object? sender, object e)
            {
                var title = engine.DocumentTitle;
                if (title.StartsWith(prefix, StringComparison.Ordinal))
                {
                    using var document = JsonDocument.Parse(title[prefix.Length..]);
                    completion.TrySetResult(document.RootElement.Clone());
                }
            }

            engine.DocumentTitleChanged += OnTitleChanged;
            try
            {
                _ = await engine.ExecuteScriptAsync(script);
                afterScript?.Invoke();
                return await completion.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
            }
            finally
            {
                engine.DocumentTitleChanged -= OnTitleChanged;
            }
        });
    }

    // Waits for a page report that the test expects. The page writes its report to the document title, and
    // WebView2 raises DocumentTitleChanged when the title changes, so the test never waits for a fixed time.
    private Task<JsonElement> WaitForReportAsync(Func<CoreWebView2, JsonElement, bool> isExpected)
    {
        return _window.InvokeAsync(async _ =>
        {
            var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            CoreWebView2? watched = null;

            void Check()
            {
                var engine = _webView.Engine;
                if (engine is null)
                {
                    return;
                }

                if (!ReferenceEquals(engine, watched))
                {
                    watched = engine;
                    engine.DocumentTitleChanged += (_, _) => Check();
                }

                var title = engine.DocumentTitle;
                if (!title.StartsWith(WebViewTestSite.ReportPrefix, StringComparison.Ordinal))
                {
                    return;
                }

                using var document = JsonDocument.Parse(title[WebViewTestSite.ReportPrefix.Length..]);
                if (isExpected(engine, document.RootElement))
                {
                    completion.TrySetResult(document.RootElement.Clone());
                }
            }

            void OnEnded(object? sender, WebViewEndedEventArgs e)
            {
                completion.TrySetException(new InvalidOperationException($"The webview ended: {e.Failure}, {e.Error}"));
            }

            void OnPageLoaded(object? sender, EventArgs e)
            {
                Check();
            }

            _webView.PageLoaded += OnPageLoaded;
            _webView.Ended += OnEnded;
            try
            {
                Check();
                return await completion.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
            }
            finally
            {
                _webView.PageLoaded -= OnPageLoaded;
                _webView.Ended -= OnEnded;
            }
        });
    }
}
