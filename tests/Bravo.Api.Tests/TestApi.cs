using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Bravo.Api.Events;
using Bravo.Api.Logging;
using Bravo.Api.Security;
using Bravo.Core.Browser;
using Bravo.Core.Files;
using Bravo.Core.Hosting;
using Bravo.Core.Network;
using Bravo.Core.PowerBIDesktop;
using Bravo.Core.PowerBIService;
using Bravo.Core.Telemetry;
using Bravo.Core.Tests.Updates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Bravo.Api.Tests;

/// <summary>
/// Runs the API on an in-memory test server, with the same services and middleware pipeline that the
/// application configures, a <see cref="FakeTimeProvider"/> that the test controls, and one allowed CORS
/// origin.
/// </summary>
internal sealed class TestApi : IAsyncDisposable
{
    public const string AllowedOrigin = "https://ui.bravo.test";

    private readonly WebApplication _app;

    private TestApi(WebApplication app, FakeTimeProvider time, RecordingLoggerProvider logs)
    {
        _app = app;
        Time = time;
        Logs = logs;

        // The test server's default host name is "localhost", which host filtering rejects.
        app.GetTestServer().BaseAddress = new Uri($"http://{SecurityServiceCollectionExtensions.AllowedHost}/");

        Client = CreateAnonymousClient();
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token.Value);
    }

    /// <summary>
    /// Gets the environment that the test host reports.
    /// </summary>
    public static BravoHostEnvironment Environment { get; } = new()
    {
        EnvironmentName = "Development",
        ApplicationVersion = "1.2.3-test.4",
        ContentRootPath = AppContext.BaseDirectory,
        AppDataDirectory = Path.Combine(Path.GetTempPath(), "Bravo.Api.Tests"),
        Culture = CultureInfo.GetCultureInfo("it-IT"),
    };

    /// <summary>
    /// Gets the common telemetry properties that the test host reports.
    /// </summary>
    public static TelemetryCommonProperties TelemetryProperties { get; } = new()
    {
        UserId = "user-of-the-test",
        SessionId = "session-of-the-test",
        RoleInstance = "computer-of-the-test",
        OperatingSystem = "Microsoft Windows NT 10.0.26100.0",
        ApplicationVersion = "1.2.3-test.4",
        Properties = new Dictionary<string, string> { ["ProductName"] = "Bravo", ["InstallScope"] = "PerUser" },
    };

    public FakeTimeProvider Time { get; }

    public RecordingLoggerProvider Logs { get; }

    /// <summary>
    /// Gets a client that sends the API token with every request.
    /// </summary>
    public HttpClient Client { get; }

    public ApiToken Token => _app.Services.GetRequiredService<ApiToken>();

    public IHostEventPublisher Events => _app.Services.GetRequiredService<IHostEventPublisher>();

    public LogBuffer LogBuffer => _app.Services.GetRequiredService<LogBuffer>();

    public InMemoryUserSettingsStore Settings => _app.Services.GetRequiredService<InMemoryUserSettingsStore>();

    public IProxyCredentialPrompt ProxyCredentialPrompt => _app.Services.GetRequiredService<IProxyCredentialPrompt>();

    public IProxyCredentialStore ProxyCredentialStore => _app.Services.GetRequiredService<IProxyCredentialStore>();

    public ITelemetryClient Telemetry => _app.Services.GetRequiredService<ITelemetryClient>();

    public IBrowserLauncher BrowserLauncher => _app.Services.GetRequiredService<IBrowserLauncher>();

    public IFilePicker FilePicker => _app.Services.GetRequiredService<IFilePicker>();

    public TestUpdateFeed UpdateFeed => _app.Services.GetRequiredService<TestUpdateFeed>();

    public IPowerBIDesktopReportSource PowerBIDesktopReportSource => _app.Services.GetRequiredService<IPowerBIDesktopReportSource>();

    public IPowerBIDesktopLauncher PowerBIDesktopLauncher => _app.Services.GetRequiredService<IPowerBIDesktopLauncher>();

    public IPowerBIGlobalServiceClient PowerBIGlobalServiceClient => _app.Services.GetRequiredService<IPowerBIGlobalServiceClient>();

    public IEntraSignInClient EntraSignInClient => _app.Services.GetRequiredService<IEntraSignInClient>();

    public ISemanticModelSource SemanticModelSource => _app.Services.GetRequiredService<ISemanticModelSource>();

    /// <param name="mapRoutes">Maps routes that exist only for the test, after the API routes.</param>
    /// <param name="environmentName">The host environment name. The default is Production.</param>
    /// <param name="configureServices">
    /// Adds or replaces services for the test, after the API services and the test host services.
    /// </param>
    public static async Task<TestApi> StartAsync(
        Action<IEndpointRouteBuilder>? mapRoutes = null,
        string? environmentName = null,
        Action<IServiceCollection>? configureServices = null)
    {
        var time = new FakeTimeProvider();
        var logs = new RecordingLoggerProvider();
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions { EnvironmentName = environmentName });
        builder.WebHost.UseTestServer();
        builder.Logging.AddProvider(logs);
        builder.Services.AddSingleton<TimeProvider>(time);
        builder.Services.AddTestHostServices();
        builder.Services.AddApi();
        builder.Services.Configure<ApiOptions>(options => options.AllowedOrigins.Add(AllowedOrigin));
        configureServices?.Invoke(builder.Services);

        var app = builder.Build();
        app.UseApi();
        mapRoutes?.Invoke(app);
        await app.StartAsync();

        return new TestApi(app, time, logs);
    }

    /// <summary>
    /// Creates a client that doesn't send the token.
    /// </summary>
    public HttpClient CreateAnonymousClient()
    {
        return _app.GetTestServer().CreateClient();
    }

    public Task StopAsync()
    {
        return _app.StopAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
