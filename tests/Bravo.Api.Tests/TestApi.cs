using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Bravo.Api.Diagnostics;
using Bravo.Api.Events;
using Bravo.Api.Security;
using Bravo.Core.Application;
using Bravo.Core.Browser;
using Bravo.Core.Files;
using Bravo.Core.Network;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.PowerBI.Service;
using Bravo.Core.Telemetry;
using Bravo.Core.Updates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Bravo.Api.Tests;

/// <summary>
/// The API composed as the application composes it, on an in-memory test server: the same services and the same
/// middleware pipeline, with a <see cref="FakeTimeProvider"/> that the test advances and one allowed CORS origin,
/// <see cref="AllowedOrigin"/>.
/// </summary>
internal sealed class TestApi : IAsyncDisposable
{
    public const string AllowedOrigin = "https://ui.bravo.test";

    /// <summary>
    /// The application information that the test host reports about itself.
    /// </summary>
    public static ApplicationInfo Application { get; } = new()
    {
        Version = "1.2.3-test.4",
        Culture = CultureInfo.GetCultureInfo("it-IT"),
        IsDevelopmentBuild = true,
    };

    /// <summary>
    /// The telemetry settings that the web UI receives in the tests. They have no connection string, as in a build
    /// that sends no telemetry.
    /// </summary>
    public static PageTelemetry PageTelemetry { get; } = new()
    {
        UserId = "user-of-the-tests",
        SessionId = "session-of-the-tests",
        Version = Application.Version,
        Properties = new Dictionary<string, string> { ["ProductName"] = "Bravo" },
    };

    private readonly WebApplication _app;

    private TestApi(WebApplication app, FakeTimeProvider time, RecordingLoggerProvider logs)
    {
        _app = app;
        Time = time;
        Logs = logs;

        // The host name that host filtering allows, instead of the default "localhost" of the test server.
        var server = app.GetTestServer();
        server.BaseAddress = new Uri($"http://{SecurityServiceCollectionExtensions.AllowedHost}/");

        Client = CreateAnonymousClient();
        Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token.Value);
    }

    public FakeTimeProvider Time { get; }

    /// <summary>
    /// The log entries that the API wrote.
    /// </summary>
    public RecordingLoggerProvider Logs { get; }

    /// <summary>
    /// A client that sends the token of the API with every request.
    /// </summary>
    public HttpClient Client { get; }

    public ApiToken Token => _app.Services.GetRequiredService<ApiToken>();

    public IHostEventPublisher Events => _app.Services.GetRequiredService<IHostEventPublisher>();

    public LogBuffer LogBuffer => _app.Services.GetRequiredService<LogBuffer>();

    public IReleaseFeed ReleaseFeed => _app.Services.GetRequiredService<IReleaseFeed>();

    public IInstallationReader InstallationReader => _app.Services.GetRequiredService<IInstallationReader>();

    public IBrowserLauncher BrowserLauncher => _app.Services.GetRequiredService<IBrowserLauncher>();

    public IFileChooser FileChooser => _app.Services.GetRequiredService<IFileChooser>();

    public IDesktopReportSource DesktopReports => _app.Services.GetRequiredService<IDesktopReportSource>();

    public IDesktopFileLauncher DesktopFileLauncher => _app.Services.GetRequiredService<IDesktopFileLauncher>();

    public IServiceDiscovery ServiceDiscovery => _app.Services.GetRequiredService<IServiceDiscovery>();

    public IEntraSignInClient EntraSignInClient => _app.Services.GetRequiredService<IEntraSignInClient>();

    public ISemanticModelSource SemanticModelSource => _app.Services.GetRequiredService<ISemanticModelSource>();

    public IAccountPictureSource AccountPictureSource => _app.Services.GetRequiredService<IAccountPictureSource>();

    public IExceptionTelemetry ExceptionTelemetry => _app.Services.GetRequiredService<IExceptionTelemetry>();

    public IProxyCredentialDialog ProxyCredentialDialog => _app.Services.GetRequiredService<IProxyCredentialDialog>();

    public IProxyCredentialStore ProxyCredentialStore => _app.Services.GetRequiredService<IProxyCredentialStore>();

    public InMemoryUserSettingsStore Settings => _app.Services.GetRequiredService<InMemoryUserSettingsStore>();

    /// <param name="mapRoutes">Adds routes that exist only for a test, after the ones of the API.</param>
    /// <param name="policies">The policies that an administrator configured; none by default.</param>
    /// <param name="telemetry">
    /// The telemetry settings that the web UI receives; by default, those of a build that sends no telemetry.
    /// </param>
    public static async Task<TestApi> StartAsync(
        Action<IEndpointRouteBuilder>? mapRoutes = null,
        ApplicationPolicies? policies = null,
        PageTelemetry? telemetry = null)
    {
        var time = new FakeTimeProvider();
        var logs = new RecordingLoggerProvider();
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseTestServer();
        builder.Logging.AddProvider(logs);
        builder.Services.AddSingleton<TimeProvider>(time);
        builder.Services.AddUseCasesOfTheTests(policies, telemetry);
        builder.Services.AddApi();
        builder.Services.Configure<ApiOptions>(options => options.AllowedOrigins.Add(AllowedOrigin));

        var app = builder.Build();
        app.UseApi();
        mapRoutes?.Invoke(app);
        await app.StartAsync();

        return new TestApi(app, time, logs);
    }

    /// <summary>
    /// A client that sends no token.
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
