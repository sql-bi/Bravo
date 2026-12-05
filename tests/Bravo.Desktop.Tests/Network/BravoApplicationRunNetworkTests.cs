using System;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Settings;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Tests.Hosting;
using Bravo.Platform.Windows.Tests.Network;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Bravo.Desktop.Tests.Network;

/// <summary>
/// Runs the application with a custom proxy in the user settings. A hosted service that the test adds sends a
/// request while the host starts, as a library that the application uses would.
/// </summary>
/// <remarks>
/// The destination is a loopback address that no connection can reach. A request that doesn't go through the
/// test proxy therefore fails without leaving the machine.
/// </remarks>
[Collection(nameof(ProcessNetworkDefaults))]
public sealed class BravoApplicationRunNetworkTests : IAsyncDisposable
{
    private readonly ProcessNetworkDefaultsScope _networkDefaults = new();
    private readonly Uri _destination = new(TestProxy.UnreachableAddress, "models");
    private readonly TemporaryDirectory _appData = new();
    private readonly FakeMainForm _mainForm = new();
    private readonly TestProxy _proxy = new();

    public BravoApplicationRunNetworkTests()
    {
        // Start from the default propagator, which writes a traceparent header, whatever the process has.
        DistributedContextPropagator.Current = DistributedContextPropagator.CreateDefaultPropagator();

        ProxySettingsFile.Write(_appData, _proxy.Address);
        _mainForm.WhileOpen = _mainForm.Close;
    }

    public async ValueTask DisposeAsync()
    {
        _networkDefaults.Dispose();

        await _proxy.DisposeAsync();
        _mainForm.Dispose();
        _appData.Dispose();
    }

    // A client that a library creates has none of the application's handlers. It uses the process default
    // proxy, which it reads on its first request.
    [Fact]
    public void Run_CustomProxyInTheSettings_SetsTheDefaultProxyBeforeTheHostStarts()
    {
        var request = RunWithLibraryRequest();

        Assert.Equal(_destination.AbsoluteUri, request.Target);
    }

    // The application's trace ID stays in its log. It isn't sent to the server or to a proxy on the way.
    [Fact]
    public void Run_RequestOfALibraryWhileAnActivityIsCurrent_HasNoTraceparentHeader()
    {
        var request = RunWithLibraryRequest();

        Assert.Null(request.TraceParent);
    }

    // The options dialog tells the user that a change to the proxy takes effect the next time the application
    // starts. That holds even if no request has been sent yet.
    [Fact]
    public void Run_ProxySettingsSavedBeforeTheFirstRequest_KeepsUsingTheProxyFromStartup()
    {
        var builder = CreateBuilder();
        builder.Services.AddHostedService(services => new SettingsChangingService(
            services.GetRequiredService<IUserSettingsStore>(),
            services.GetRequiredService<IHttpClientFactory>(),
            _destination));
        using var app = builder.Build();

        app.Run();

        var request = Assert.Single(_proxy.Requests);
        Assert.Equal(_destination.AbsoluteUri, request.Target);
    }

    // Runs the application with a hosted service that sends one request, and returns the request that the
    // test proxy received.
    private TestProxyRequest RunWithLibraryRequest()
    {
        var builder = CreateBuilder();
        builder.Services.AddHostedService(_ => new LibraryService(_destination));
        using var app = builder.Build();

        app.Run();

        return Assert.Single(_proxy.Requests);
    }

    private BravoApplicationBuilder CreateBuilder()
    {
        var builder = TestHost.CreateBuilder(_appData);
        builder.Services.AddSingleton<IMainForm>(_mainForm);

        return builder;
    }

    private sealed class LibraryService(Uri destination) : IHostedService
    {
        private readonly Uri _destination = destination;

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            using var client = new HttpClient();
            using var activity = new Activity("Bravo.Tests.Library").Start();
            using var response = await client.GetAsync(_destination, cancellationToken);
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class SettingsChangingService(
        IUserSettingsStore settings,
        IHttpClientFactory clientFactory,
        Uri destination) : IHostedService
    {
        private readonly IUserSettingsStore _settings = settings;
        private readonly IHttpClientFactory _clientFactory = clientFactory;
        private readonly Uri _destination = destination;

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            var noProxy = _settings.Current with { Proxy = new ProxySettings { Type = ProxyType.None } };
            await _settings.SaveAsync(noProxy, cancellationToken);

            using var client = _clientFactory.CreateClient();
            using var response = await client.GetAsync(_destination, cancellationToken);
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
