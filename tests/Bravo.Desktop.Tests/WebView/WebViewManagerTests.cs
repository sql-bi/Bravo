using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Bravo.Api.Security;
using Bravo.Api.Server;
using Bravo.Api.Tests;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Tests.Hosting;
using Bravo.Desktop.WebView;
using Bravo.Platform.Windows.Network;
using Bravo.Platform.Windows.Tests.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using NSubstitute;
using Xunit;

namespace Bravo.Desktop.Tests.WebView;

/// <summary>
/// Tests <see cref="WebViewManager"/> with the real WebView2 Runtime, in a window on a thread with a message
/// loop, with a test page in place of the web UI. The API is the one that the application builds, on a real
/// socket. The WebView2 user data folder is in a temporary directory.
/// </summary>
public sealed class WebViewManagerTests : IAsyncLifetime
{
    private const string PrefersDarkScript = "matchMedia('(prefers-color-scheme: dark)').matches";

    // The page sends a POST request to its telemetry ingestion endpoint, as the Application Insights JavaScript
    // SDK does, and writes the outcome to the document title.
    private const string PostToIngestionScript = """
        fetch("https://ingestion.bravo.test/v2/track", { method: "POST", body: "[]" })
          .then(response => "status " + response.status, () => "failed")
          .then(result => { document.title = "ingestion:" + JSON.stringify({ result }); });
        """;

    private const int SequentialConnections = 20;

    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

    // No server has this host name. Only a test proxy responds for it.
    private static readonly Uri s_ingestion = new("https://ingestion.bravo.test/");

    private readonly TemporaryDirectory _appData = new();
    private readonly WebViewTestSite _site = new();
    private readonly WebViewTestWindow _window = new();
    private readonly RecordingLoggerProvider _logs = new();
    private readonly BravoApplication _app;
    private readonly RequestLog _requests;
    private WebViewManager _manager;
    private CoreWebView2Controller? _holder;

    public WebViewManagerTests()
    {
        var builder = TestHost.CreateBuilder(_appData);
        builder.Logging.AddProvider(_logs);
        builder.Services.Configure<WebViewOptions>(_site.Configure);
        _app = builder.Build();
        _requests = new RequestLog(_app.Services.GetRequiredService<DiagnosticListener>());
        _manager = CreateManager();
    }

    public async ValueTask InitializeAsync()
    {
        await _app.StartAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _window.InvokeAsync(_ => CloseAsync(_manager));
        await ReleaseUserDataFolderAsync();
        await _window.DisposeAsync();
        _requests.Dispose();
        await _app.DisposeAsync();
        _site.Dispose();
        _appData.Dispose();
    }

    [Fact]
    public async Task Start_HostPage_IsServedFromTheAppOrigin()
    {
        await StartAndReadReportAsync();

        var source = await _window.GetAsync(_ => _manager.CoreWebView2!.Source);
        Assert.Equal("https://bravo.invalid/index.html", source);
    }

    [Fact]
    public async Task Start_WebView2Created_LogsTheRuntimeVersionWithATraceId()
    {
        await StartAndReadReportAsync();

        var version = await _window.GetAsync(_ => _manager.CoreWebView2!.Environment.BrowserVersionString);
        var record = Assert.Single(GetLogRecords());
        Assert.Equal(1, record.EventId.Id);
        Assert.Contains(version, record.Message, StringComparison.Ordinal);
        Assert.NotNull(record.TraceId);
    }

    [Fact]
    public async Task Start_HostPage_HasTheApiAddressAndTokenBeforeItsFirstScriptRuns()
    {
        var report = await StartAndReadReportAsync();

        var address = _app.Services.GetRequiredService<IApiAddressProvider>().GetAddress();
        var connection = report.GetProperty("connection");
        Assert.Equal(address.GetLeftPart(UriPartial.Authority), connection.GetProperty("address").GetString());
        Assert.Equal(_app.Services.GetRequiredService<ApiToken>().Value, connection.GetProperty("token").GetString());
    }

    [Fact]
    public async Task Start_PageTriesToReplaceTheConnection_KeepsTheHostConnection()
    {
        var report = await StartAndReadReportAsync();

        Assert.True(report.GetProperty("unchanged").GetBoolean());
    }

    [Fact]
    public async Task Start_DocumentFromAnotherOrigin_HasNoConnection()
    {
        var report = await StartAndReadReportAsync();

        Assert.Equal("undefined in null", report.GetProperty("otherOrigin").GetString());
    }

    [Fact]
    public async Task Start_PageCallsTheApiWithTheToken_SucceedsAfterAPreflightRequest()
    {
        var report = await StartAndReadReportAsync();

        await AssertApiRespondedAsync(report);
        Assert.Equal(["OPTIONS /options", "GET /options"], _requests.Requests);
    }

    [Fact]
    public async Task Start_Settings_DisableWhatTheWebUIDoesNotUse()
    {
        await StartAndReadReportAsync();

        var enabled = await _window.GetAsync(_ =>
        {
            var settings = _manager.CoreWebView2!.Settings;

            return new[]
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
            };
        });
        Assert.All(enabled, Assert.False);
    }

    // The control is hidden until the page has loaded, so Windows Forms didn't select it when the form was
    // activated. The test doesn't see the keyboard focus, which the selected control gets when the form is
    // active. Check it by hand.
    [Fact]
    public async Task Start_PageLoaded_ShowsAndSelectsTheControl()
    {
        await StartAndReadReportAsync();

        var (isVisible, isSelected) = await _window.GetAsync(form =>
        {
            var webView = Assert.IsType<WebView2>(Assert.Single(form.Controls));

            return (webView.Visible, ReferenceEquals(form.ActiveControl, webView));
        });
        Assert.True(isVisible);
        Assert.True(isSelected);
    }

    [Fact]
    public async Task Navigate_UrlOutsideTheAppOrigin_IsCanceledAndThePageStays()
    {
        await StartAndReadReportAsync();

        var (isSuccess, status, source) = await _window.InvokeAsync(async _ =>
        {
            var coreWebView = _manager.CoreWebView2!;
            var completed = new TaskCompletionSource<CoreWebView2NavigationCompletedEventArgs>();
            coreWebView.NavigationCompleted += (_, e) => completed.TrySetResult(e);
            coreWebView.Navigate("https://example.com/");
            var result = await completed.Task.WaitAsync(s_timeout);

            return (result.IsSuccess, result.WebErrorStatus, coreWebView.Source);
        });

        Assert.False(isSuccess);
        Assert.Equal(CoreWebView2WebErrorStatus.OperationCanceled, status);
        Assert.Equal("https://bravo.invalid/index.html", source);
    }

    [Fact]
    public async Task WindowOpen_FromThePage_OpensNoWindow()
    {
        await StartAndReadReportAsync();

        var opened = await _window.InvokeAsync(_ =>
            _manager.CoreWebView2!.ExecuteScriptAsync("String(window.open('https://example.com/'))"));

        Assert.Equal("\"null\"", opened);
    }

    // The page requests the notifications permission, which the web UI never uses, and writes the result of the
    // request and the permission state afterward to the document title. If the manager didn't decide the
    // request, WebView2 would prompt the user and the page would wait.
    [Fact]
    public async Task PermissionRequested_PermissionThatTheWebUIDoesNotUse_IsDeniedAndNotSaved()
    {
        await StartAndReadReportAsync();

        var permission = await RunInPageAsync("permission:", """
            (async () => {
              const result = await Notification.requestPermission();
              const after = (await navigator.permissions.query({ name: "notifications" })).state;
              document.title = "permission:" + JSON.stringify({ result, after });
            })();
            """);

        Assert.Equal("denied", permission.GetProperty("result").GetString());
        Assert.Equal("prompt", permission.GetProperty("after").GetString());
    }

    // The machine that runs the tests has one of the two app modes. The test runs with both themes, so one of
    // the two runs sets WebView2 to the color scheme that the machine doesn't use.
    [Theory]
    [InlineData(Theme.Dark, "true")]
    [InlineData(Theme.Light, "false")]
    public async Task Start_ThemeSetBeforeStart_IsThePreferredColorSchemeOfThePage(Theme theme, string prefersDark)
    {
        await _window.InvokeAsync(_ => _manager.SetTheme(theme, Color.Black));

        await StartAndReadReportAsync();

        var result = await _window.InvokeAsync(_ => _manager.CoreWebView2!.ExecuteScriptAsync(PrefersDarkScript));
        Assert.Equal(prefersDark, result);
    }

    // The page listens for the change event of the color scheme media query, as the web UI does, and writes the
    // new value to the document title.
    [Fact]
    public async Task SetTheme_AfterThePageLoaded_ChangesThePreferredColorScheme()
    {
        await _window.InvokeAsync(_ => _manager.SetTheme(Theme.Light, Color.White));
        await StartAndReadReportAsync();

        var change = await RunInPageAsync(
            "scheme:",
            """
            matchMedia("(prefers-color-scheme: dark)").addEventListener("change", event => {
              document.title = "scheme:" + JSON.stringify({ dark: event.matches });
            });
            """,
            () => _manager.SetTheme(Theme.Dark, Color.Black));

        Assert.True(change.GetProperty("dark").GetBoolean());
    }

    // The test ends the render process instead of crashing it. A crash makes WebView2 write a minidump, which
    // Windows can send to Microsoft.
    [Fact]
    public async Task ProcessFailed_RenderProcessExited_ReloadsThePage()
    {
        await StartAndReadReportAsync();

        var reloaded = WaitForReportAsync((_, report) => report.GetProperty("loads").GetInt32() == 2);
        await KillProcessAsync(process =>
            process.AssociatedFrameInfos.Any(frame => frame.FrameKind == CoreWebView2FrameKind.MainFrame));

        var report = await reloaded;
        await AssertApiRespondedAsync(report);

        // First the process failure log record, and then the recovery log record.
        var records = GetLogRecords()
            .Where(record => record is { EventId.Id: 2, Level: LogLevel.Warning } or { EventId.Id: 3 })
            .Select(record => (record.Level, record.EventId.Id));
        Assert.Equal([(LogLevel.Warning, 2), (LogLevel.Information, 3)], records);
    }

    [Fact]
    public async Task ProcessFailed_GpuProcessExited_LogsItAndDoesNotReload()
    {
        var report = await StartAndReadReportAsync();
        var failed = _window.InvokeAsync(async _ =>
        {
            var completion = new TaskCompletionSource<CoreWebView2ProcessFailedKind>();
            _manager.CoreWebView2!.ProcessFailed += (_, e) => completion.TrySetResult(e.ProcessFailedKind);

            return await completion.Task.WaitAsync(s_timeout);
        });

        await KillProcessAsync(process => process.ProcessInfo.Kind == CoreWebView2ProcessKind.Gpu);

        Assert.Equal(CoreWebView2ProcessFailedKind.GpuProcessExited, await failed);
        Assert.Equal(1, report.GetProperty("loads").GetInt32());
        Assert.Contains(GetLogRecords(), record => record is { EventId.Id: 2, Level: LogLevel.Information });
        Assert.DoesNotContain(GetLogRecords(), record => record.EventId.Id == 3);
    }

    [Fact]
    public async Task BrowserProcessExited_BrowserProcessKilled_CreatesANewControlWithThePage()
    {
        await StartAndReadReportAsync();
        var first = await _window.GetAsync(_ => _manager.CoreWebView2!);

        var recreated = WaitForReportAsync((coreWebView, _) => !ReferenceEquals(coreWebView, first));
        var browserProcessId = await _window.GetAsync(_ => (int)first.BrowserProcessId);
        using (var browser = Process.GetProcessById(browserProcessId))
        {
            browser.Kill();
        }

        var report = await recreated;
        await AssertApiRespondedAsync(report);
    }

    // Windows can end the render process and then the browser process, for example when memory is low. The
    // reload of the page then does nothing, and the recovery from the browser process exit creates a new
    // control.
    [Fact]
    public async Task ProcessFailed_BrowserProcessExitsAfterTheRenderProcess_CreatesANewControlWithThePage()
    {
        await StartAndReadReportAsync();
        var first = await _window.GetAsync(_ => _manager.CoreWebView2!);
        await _window.InvokeAsync(_ =>
        {
            var browserProcessId = (int)first.BrowserProcessId;

            // This handler runs after the manager's handler, which has queued the reload, and before the reload.
            first.ProcessFailed += (_, e) =>
            {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                {
                    using var browser = Process.GetProcessById(browserProcessId);
                    browser.Kill();
                    browser.WaitForExit();
                }
            };
        });

        var recreated = WaitForReportAsync((coreWebView, _) => !ReferenceEquals(coreWebView, first));
        await KillProcessAsync(process =>
            process.AssociatedFrameInfos.Any(frame => frame.FrameKind == CoreWebView2FrameKind.MainFrame));

        await AssertApiRespondedAsync(await recreated);
        Assert.DoesNotContain(GetLogRecords(), record => record.EventId.Id == 4);
    }

    // The test ends the browser process as soon as WebView2 reports it, which is before the manager has
    // navigated to the page. The recovery from the browser process exit creates another control, and what the
    // first control was doing must not end the application.
    [Fact]
    public async Task BrowserProcessExited_BeforeThePageIsLoaded_CreatesANewControlWithThePage()
    {
        var report = WaitForReportAsync((_, _) => true);
        await _window.InvokeAsync(form =>
        {
            // The manager adds the control to the form just before it starts to initialize the control, which
            // starts the browser process.
            form.ControlAdded += OnControlAdded;
            _manager.Start(form);

            void OnControlAdded(object? sender, ControlEventArgs e)
            {
                form.ControlAdded -= OnControlAdded;
                var environment = _manager.Environment!;
                environment.ProcessInfosChanged += OnProcessInfosChanged;

                void OnProcessInfosChanged(object? sender, object e)
                {
                    var browser = environment.GetProcessInfos().FirstOrDefault(process => process.Kind == CoreWebView2ProcessKind.Browser);
                    if (browser is not null)
                    {
                        environment.ProcessInfosChanged -= OnProcessInfosChanged;
                        using var process = Process.GetProcessById(browser.ProcessId);
                        process.Kill();
                    }
                }
            }
        });

        await AssertApiRespondedAsync(await report);
        Assert.Contains(GetLogRecords(), record => record.EventId.Id == 3);
        Assert.DoesNotContain(GetLogRecords(), record => record.EventId.Id == 4);
    }

    // Requests to the API on the loopback address don't go through the proxy. The page reached the API, and the
    // proxy received no request for it.
    [Fact]
    public async Task Start_CustomProxy_SendsTheTelemetryRequestsThroughItAndTheApiRequestsDirectly()
    {
        await using var proxy = new TestProxy();
        UseProxy(proxy, new CredentialCache());
        var report = await StartAndReadReportAsync();

        await RunInPageAsync("ingestion:", PostToIngestionScript);

        await AssertApiRespondedAsync(report);
        Assert.Equal("CONNECT", GetIngestionRequests(proxy)[0].Method);
        Assert.DoesNotContain(proxy.Requests, request => request.Target.Contains("127.0.0.1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task BasicAuthenticationRequested_ProxyAndStoredCredentials_SendsThem()
    {
        var credentials = new NetworkCredential("test-user", "test-password");
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""], Accepts = credentials };
        UseProxy(proxy, credentials);
        await StartAndReadReportAsync();

        await RunInPageAsync("ingestion:", PostToIngestionScript);

        Assert.Contains(GetIngestionRequests(proxy), request => request.AuthorizationScheme == "Basic");
        Assert.DoesNotContain(GetLogRecords(), record => record.EventId.Id == 5);
    }

    // The WebView2 authentication dialog would keep the request pending until the user responded. Instead, the
    // request fails immediately.
    [Fact]
    public async Task BasicAuthenticationRequested_NoStoredCredentials_CancelsTheRequestAndLogsAWarning()
    {
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""] };
        UseProxy(proxy, new CredentialCache());
        await StartAndReadReportAsync();

        var posted = await RunInPageAsync("ingestion:", PostToIngestionScript);

        Assert.Equal("failed", posted.GetProperty("result").GetString());
        Assert.All(GetIngestionRequests(proxy), request => Assert.Null(request.AuthorizationScheme));
        var record = Assert.Single(GetLogRecords(), record => record.EventId.Id == 5);
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("127.0.0.1", record.Message, StringComparison.Ordinal);
    }

    // WebView2 requests the credentials again after the proxy server has rejected them. Sending the same
    // credentials again and again could lock the user's account.
    [Fact]
    public async Task BasicAuthenticationRequested_ProxyRejectsTheStoredCredentials_SendsThemOnlyOnce()
    {
        var accepted = new NetworkCredential("test-user", "new-password");
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""], Accepts = accepted };
        UseProxy(proxy, new NetworkCredential("test-user", "old-password"));
        await StartAndReadReportAsync();

        var posted = await RunInPageAsync("ingestion:", PostToIngestionScript);

        Assert.Equal("failed", posted.GetProperty("result").GetString());
        _ = Assert.Single(GetIngestionRequests(proxy), request => request.AuthorizationScheme == "Basic");
        var record = Assert.Single(GetLogRecords(), record => record.EventId.Id == 7);
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("127.0.0.1", record.Message, StringComparison.Ordinal);
    }

    // The user stores other credentials after the proxy server has rejected the first ones. How many tunnels
    // Chromium then opens with the new credentials varies from run to run, so only the order is asserted: the
    // old credentials once, then the new ones.
    [Fact]
    public async Task BasicAuthenticationRequested_StoredCredentialsChangedAfterTheProxyRejectedThem_SendsTheNewOnes()
    {
        var accepted = new NetworkCredential("test-user", "new-password");
        await using var proxy = new TestProxy { Challenges = ["Basic realm=\"test\""], Accepts = accepted };
        var stored = Substitute.For<ICredentials>();
        stored.GetCredential(default!, default!).ReturnsForAnyArgs(new NetworkCredential("test-user", "old-password"), accepted);
        UseProxy(proxy, stored);
        await StartAndReadReportAsync();

        await RunInPageAsync("ingestion:", PostToIngestionScript);

        var authenticated = GetIngestionRequests(proxy).Where(request => request.AuthorizationScheme == "Basic").ToList();
        Assert.True(authenticated.Count > 1);
        Assert.False(authenticated[0].HasAcceptedCredentials);
        Assert.All(authenticated.Skip(1), request => Assert.True(request.HasAcceptedCredentials));
        Assert.DoesNotContain(GetLogRecords(), record => record.EventId.Id is 5 or 7);
    }

    // The manager turns off Chromium's random client ports, which make some connections to the loopback address
    // fail. The page opens one connection after another to the same server. With random ports, a client port
    // is almost never 1 to 16 above the previous one. Without them, most are, because the ports increase by
    // one, or by a few more when other processes open connections in between.
    [Fact]
    public async Task Start_SuccessiveLoopbackConnections_UseSequentialClientPorts()
    {
        await using var server = new ClientPortServer();
        await StartAndReadReportAsync();

        var result = await RunInPageAsync("connections:", GetSequentialConnectionsScript(server.Address));

        var ports = server.ClientPorts;
        var steps = ports.Zip(ports.Skip(1), (previous, next) => next - previous);
        var increments = steps.Count(step => step is > 0 and <= 16);
        Assert.True(
            increments >= SequentialConnections / 2,
            $"The client ports: {string.Join(", ", ports)}. The page: {result}.");
    }

    // The browser process of an earlier run, which was started with another proxy, still uses the user data
    // folder. The manager creates the control again after that process has exited.
    [Fact]
    public async Task Start_UserDataFolderInUseWithOtherArguments_RetriesUntilTheFolderIsReleased()
    {
        var time = new FakeTimeProvider();
        _manager.Dispose();
        _manager = CreateManager(timeProvider: time);
        await HoldUserDataFolderAsync();

        var report = WaitForReportAsync((_, _) => true);
        await _window.InvokeAsync(form => _manager.Start(form));
        await WaitForLogRecordAsync(eventId: 6);
        await ReleaseUserDataFolderAsync();

        // The folder was released on the UI thread after the log record was written, so the manager is already
        // waiting for the retry delay.
        time.Advance(TimeSpan.FromSeconds(1));

        await AssertApiRespondedAsync(await report);
        Assert.Equal([6, 1], GetLogRecords().Select(record => record.EventId.Id));
    }

    [Fact]
    public async Task Start_HostPageNotFound_RaisesFailedWithHostPageNotFound()
    {
        using var site = new WebViewTestSite(hasHostPage: false);
        var options = new WebViewOptions();
        site.Configure(options);
        using var manager = CreateManager(options: options);

        var failed = await StartUntilFailedAsync(manager);

        Assert.Equal(WebViewFailure.HostPageNotFound, failed.Failure);
        Assert.Null(failed.Exception);
        var record = Assert.Single(GetLogRecords());
        Assert.Equal((LogLevel.Error, 4), (record.Level, record.EventId.Id));
    }

    // The folder has no WebView2 Runtime, as on a computer where none is installed. A missing runtime is
    // anticipated, so the exception isn't sent as telemetry.
    [Fact]
    public async Task Start_WebView2RuntimeNotFound_RaisesFailedWithRuntimeNotFound()
    {
        var telemetry = Substitute.For<ITelemetryClient>();
        var options = new WebViewOptions();
        _site.Configure(options);
        options.BrowserExecutableFolder = _appData.Combine("NoWebView2Runtime");
        Directory.CreateDirectory(options.BrowserExecutableFolder);
        using var manager = CreateManager(options: options, telemetry: telemetry);

        var failed = await StartUntilFailedAsync(manager);

        Assert.Equal(WebViewFailure.RuntimeNotFound, failed.Failure);
        _ = Assert.IsType<WebView2RuntimeNotFoundException>(failed.Exception);
        telemetry.DidNotReceiveWithAnyArgs().TrackException(default!);
        var record = Assert.Single(GetLogRecords());
        Assert.Equal((LogLevel.Error, 4), (record.Level, record.EventId.Id));
        Assert.NotNull(record.TraceId);
    }

    // The user data folder is still in use when the timeout elapses, so the control can't be created. A WebView2
    // exception that ends the application is sent as telemetry.
    [Fact]
    public async Task Start_UserDataFolderStillInUseAfterTheWait_RaisesFailedAndTracksTheException()
    {
        // Every clock read advances it by a minute, so the timeout has elapsed at the first failure.
        var time = new FakeTimeProvider { AutoAdvanceAmount = TimeSpan.FromMinutes(1) };
        var telemetry = Substitute.For<ITelemetryClient>();
        using var manager = CreateManager(timeProvider: time, telemetry: telemetry);
        await HoldUserDataFolderAsync();

        var failed = await StartUntilFailedAsync(manager);

        Assert.Equal(WebViewFailure.InitializationFailed, failed.Failure);

        // HRESULT_FROM_WIN32(ERROR_INVALID_STATE), which means that the folder is still in use.
        Assert.Equal(unchecked((int)0x8007139F), Assert.IsType<COMException>(failed.Exception).HResult);
        telemetry.Received(1).TrackException(failed.Exception);

        // The failure is logged in the activity of the creation, so the log record has a trace ID.
        var record = Assert.Single(GetLogRecords(), record => record.EventId.Id == 4);
        Assert.NotNull(record.TraceId);
    }

    // An exception from the application's own code is a defect. It ends the message loop like any other
    // unhandled exception, and the user doesn't get the message about a WebView2 failure.
    [Fact]
    public async Task Start_ApplicationCodeThrows_IsNotReportedAsAWebView2Failure()
    {
        var apiAddress = Substitute.For<IApiAddressProvider>();
        apiAddress.GetAddress().Returns(_ => throw new InvalidOperationException("The server hasn't started."));
        using var manager = CreateManager(apiAddress: apiAddress);
        var hasFailed = false;
        manager.Failed += (_, _) => hasFailed = true;
        var window = new WebViewTestWindow();

        await window.InvokeAsync(form => manager.Start(form));

        // Disposing the window waits for its message loop and throws the exception that ended the loop.
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => window.DisposeAsync().AsTask());
        Assert.Equal("The server hasn't started.", exception.Message);
        Assert.False(hasFailed);
        Assert.Empty(GetLogRecords());
    }

    // The page sends requests to the server one at a time, each after the response to the previous one, and
    // writes the number of failed requests to the document title.
    private static string GetSequentialConnectionsScript(Uri server)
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

    // Creates a manager as the application does, except for the arguments that the test specifies.
    private WebViewManager CreateManager(
        WebViewOptions? options = null,
        WebViewProxy? proxy = null,
        TimeProvider? timeProvider = null,
        ITelemetryClient? telemetry = null,
        IApiAddressProvider? apiAddress = null)
    {
        var services = _app.Services;
        var managerOptions = options is null
            ? services.GetRequiredService<IOptions<WebViewOptions>>()
            : Options.Create(options);
        timeProvider ??= TimeProvider.System;

        return new WebViewManager(
            managerOptions,
            apiAddress ?? services.GetRequiredService<IApiAddressProvider>(),
            services.GetRequiredService<ApiToken>(),
            proxy ?? services.GetRequiredService<WebViewProxy>(),
            new WebViewRecoveryLimiter(timeProvider),
            timeProvider,
            telemetry ?? services.GetRequiredService<ITelemetryClient>(),
            services.GetRequiredService<ILogger<WebViewManager>>());
    }

    // Configures a custom proxy for the telemetry ingestion endpoint that the page calls, with the credentials
    // that the user stored. It replaces the test's manager, which hasn't started yet.
    private void UseProxy(TestProxy proxy, ICredentials credentials)
    {
        var settings = new ProxySettings { Type = ProxyType.Custom, Address = proxy.Address.Authority };
        _manager.Dispose();
        _manager = CreateManager(proxy: new WebViewProxy(ApplicationProxy.Create(settings), credentials, s_ingestion));
    }

    // Returns the requests that the proxy received for the telemetry ingestion endpoint. WebView2 can also send
    // requests of its own through the proxy.
    private static List<TestProxyRequest> GetIngestionRequests(TestProxy proxy)
    {
        return [.. proxy.Requests.Where(request => request.Target.StartsWith($"{s_ingestion.Host}:", StringComparison.Ordinal))];
    }

    private List<RecordedLog> GetLogRecords()
    {
        return [.. _logs.Records.Where(record => record.Category == typeof(WebViewManager).FullName)];
    }

    private async Task WaitForLogRecordAsync(int eventId)
    {
        var start = Stopwatch.GetTimestamp();
        while (!GetLogRecords().Exists(record => record.EventId.Id == eventId))
        {
            Assert.True(Stopwatch.GetElapsedTime(start) < s_timeout, $"The log record {eventId} wasn't written in time.");
            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }
    }

    // Ends the WebView2 process that the predicate selects, as Task Manager does.
    private async Task KillProcessAsync(Func<CoreWebView2ProcessExtendedInfo, bool> predicate)
    {
        // A WebView2 object can be used only on the UI thread, so only the process ID leaves it.
        var processId = await _window.InvokeAsync(async _ =>
        {
            var processes = await _manager.CoreWebView2!.Environment.GetProcessExtendedInfosAsync();

            return processes.First(predicate).ProcessInfo.ProcessId;
        });
        using var process = Process.GetProcessById(processId);
        process.Kill();
    }

    // Disposes the manager and waits until WebView2 raises BrowserProcessExited. The browser process has then
    // exited and released the user data folder, so the test's directory can be deleted.
    private static async Task CloseAsync(WebViewManager manager)
    {
        if (manager.CoreWebView2?.Environment is { } environment)
        {
            await CloseUntilExitedAsync(environment, manager.Dispose);
        }
        else
        {
            manager.Dispose();
        }
    }

    // Starts a browser process with other browser arguments, like the process of an earlier run with another
    // proxy. It uses the test's user data folder until the test releases the folder or ends.
    private async Task HoldUserDataFolderAsync()
    {
        _holder = await _window.InvokeAsync(async form =>
        {
            var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = "--no-proxy-server" };
            var environment = await CoreWebView2Environment.CreateAsync(null, _site.UserDataFolder, options);

            return await environment.CreateCoreWebView2ControllerAsync(form.Handle);
        });
    }

    private async Task ReleaseUserDataFolderAsync()
    {
        if (_holder is not { } holder)
        {
            return;
        }

        _holder = null;
        await _window.InvokeAsync(_ => CloseUntilExitedAsync(holder.CoreWebView2.Environment, holder.Close));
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

    // Asserts that the page called the API and got a response. If it didn't, the failure message lists the
    // requests that the host received and how it responded, the manager's log records, and the WebView2 Runtime
    // version, which show whether WebView2 or the host blocked the call.
    private async Task AssertApiRespondedAsync(JsonElement report)
    {
        var options = report.GetProperty("options").GetString();
        if (options == "status 200")
        {
            return;
        }

        var runtime = await _window.GetAsync(_ => _manager.CoreWebView2?.Environment.BrowserVersionString);
        var records = GetLogRecords().Select(record => $"{record.Level} {record.EventId.Id}: {record.Message}");
        Assert.Fail($"""
            The page's call to the API: {options}.
            Requests that the host started: [{string.Join(", ", _requests.Requests)}]; completed: [{string.Join(", ", _requests.Responses)}].
            WebView2 Runtime version: {runtime ?? "none"}. Log records of the manager: [{string.Join("; ", records)}].
            """);
    }

    // Starts the manager, waits for the Failed event, and then disposes the manager.
    private Task<WebViewFailedEventArgs> StartUntilFailedAsync(WebViewManager manager)
    {
        return _window.InvokeAsync(async form =>
        {
            var completion = new TaskCompletionSource<WebViewFailedEventArgs>();
            manager.Failed += (_, e) => completion.TrySetResult(e);
            manager.Start(form);
            var result = await completion.Task.WaitAsync(s_timeout);
            manager.Dispose();

            return result;
        });
    }

    private async Task<JsonElement> StartAndReadReportAsync()
    {
        var report = WaitForReportAsync((_, _) => true);
        await _window.InvokeAsync(form => _manager.Start(form));

        return await report;
    }

    // Runs a script in the page and waits for its result, which the script writes to the document title as JSON
    // after a prefix. The test can pass an action that runs after the script has started and that triggers what
    // the script waits for.
    private Task<JsonElement> RunInPageAsync(string prefix, string script, Action? afterScript = null)
    {
        return _window.InvokeAsync(async form =>
        {
            var coreWebView = _manager.CoreWebView2!;
            var completion = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnTitleChanged(object? sender, object e)
            {
                if (TryReadTitle(coreWebView, prefix) is { } result)
                {
                    completion.TrySetResult(result);
                }
            }

            coreWebView.DocumentTitleChanged += OnTitleChanged;
            try
            {
                _ = await coreWebView.ExecuteScriptAsync(script);
                afterScript?.Invoke();

                return await completion.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
            }
            finally
            {
                coreWebView.DocumentTitleChanged -= OnTitleChanged;
            }
        });
    }

    // Returns the JSON that follows the prefix in the document title, or null if the title doesn't start with the
    // prefix.
    private static JsonElement? TryReadTitle(CoreWebView2 coreWebView, string prefix)
    {
        var title = coreWebView.DocumentTitle;
        if (!title.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        using var document = JsonDocument.Parse(title[prefix.Length..]);

        return document.RootElement.Clone();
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
                var coreWebView = _manager.CoreWebView2;
                if (coreWebView is null)
                {
                    return;
                }

                if (!ReferenceEquals(coreWebView, watched))
                {
                    watched = coreWebView;
                    coreWebView.DocumentTitleChanged += (_, _) => Check();
                }

                if (TryReadTitle(coreWebView, WebViewTestSite.ReportPrefix) is { } report && isExpected(coreWebView, report))
                {
                    completion.TrySetResult(report);
                }
            }

            void OnFailed(object? sender, WebViewFailedEventArgs e)
            {
                completion.TrySetException(new InvalidOperationException($"WebView2 failed: {e.Failure}, {e.Exception}"));
            }

            void OnNavigationCompleted(object? sender, EventArgs e)
            {
                Check();
            }

            _manager.NavigationCompleted += OnNavigationCompleted;
            _manager.Failed += OnFailed;
            try
            {
                Check();

                return await completion.Task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
            }
            finally
            {
                _manager.NavigationCompleted -= OnNavigationCompleted;
                _manager.Failed -= OnFailed;
            }
        });
    }
}
