using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Events;
using Bravo.Api.Tests;
using Bravo.Core.Activation;
using Bravo.Desktop.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace Bravo.Desktop.Tests.Hosting;

public sealed class BravoApplicationRunTests : IDisposable
{
    private readonly TemporaryDirectory _appData = new();
    private readonly FakeMainForm _mainForm = new();
    private readonly RecordingLoggerProvider _logs = new();

    public void Dispose()
    {
        _mainForm.Dispose();
        _appData.Dispose();
    }

    [Fact]
    public void Run_MainFormClosed_ReturnsSuccess()
    {
        using var app = CreateBuilder().Build();
        _mainForm.WhileOpen = _mainForm.Close;

        var exitCode = app.Run();

        Assert.Equal(ExitCode.Success, exitCode);
        Assert.Equal(1, _mainForm.MessageLoops);
    }

    [Fact]
    public void Run_HostStopsWhileTheMainFormIsOpen_ClosesTheMainForm()
    {
        using var app = CreateBuilder().Build();
        var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
        _mainForm.WhileOpen = lifetime.StopApplication;

        app.Run();

        Assert.Equal(1, _mainForm.CloseRequests);
    }

    [Fact]
    public void Run_HostStopsAfterTheMainFormWasClosed_DoesNotCloseItAgain()
    {
        using var app = CreateBuilder().Build();
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        Assert.Equal(0, _mainForm.CloseRequests);
    }

    [Fact]
    public void Run_HostAlreadyStopping_DoesNotShowTheMainForm()
    {
        var builder = CreateBuilder();
        builder.Services.AddHostedService<StoppingService>();
        using var app = builder.Build();

        app.Run();

        Assert.Equal(0, _mainForm.MessageLoops);
    }

    [Fact]
    public void Run_ActivationArgumentsOfThisStart_ArePublishedToTheWebUI()
    {
        var arguments = new AppActivationArguments { ServerName = "localhost:12345", DatabaseName = "db" };
        var options = new BravoApplicationOptions { EnvironmentName = Environments.Development, ActivationArguments = arguments };
        var events = Substitute.For<IHostEventPublisher>();
        var builder = CreateBuilder(options);
        builder.Services.AddSingleton(events);
        using var app = builder.Build();
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        events.Received(1).PublishActivation(arguments);
    }

    [Fact]
    public void Run_StartAndEnd_AreLoggedWithTheVersionAndTheExitCode()
    {
        using var app = CreateBuilder().Build();
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        var records = _logs.Records.Where(record => record.Category == typeof(BravoApplication).FullName).ToList();
        var started = Assert.Single(records, record => record.EventId.Id == 1);
        var ended = Assert.Single(records, record => record.EventId.Id == 3);
        Assert.Equal(LogLevel.Information, started.Level);
        Assert.StartsWith($"Bravo {TestHost.Version} started. Development build: True.", started.Message, StringComparison.Ordinal);
        Assert.Equal("Bravo exited with exit code 0.", ended.Message);
    }

    // When a hosted service fails, the host stops without reporting an error itself, so the process would exit
    // as if the user had closed it.
    [Fact]
    public void Run_BackgroundServiceFailsWhileTheHostStarts_ThrowsItsException()
    {
        var exception = new InvalidOperationException("It failed.");
        var builder = CreateBuilder();
        builder.Services.AddHostedService(_ => new EndingService(FailAsync(exception)));
        builder.Services.AddHostedService<SlowStartingService>();
        using var app = builder.Build();

        var thrown = Assert.Throws<InvalidOperationException>(() => app.Run());

        Assert.Same(exception, thrown);
    }

    [Fact]
    public void Run_MessageLoopThrows_StopsTheHostAndThrowsTheException()
    {
        var exception = new InvalidOperationException("The main form failed.");
        using var app = CreateBuilder().Build();
        _mainForm.WhileOpen = () => throw exception;

        var thrown = Assert.Throws<InvalidOperationException>(() => app.Run());

        Assert.Same(exception, thrown);
        Assert.True(app.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopped.IsCancellationRequested);
    }

    [Fact]
    public void Run_MessageLoopThrowsAndTheHostFailsToStop_ThrowsBothExceptions()
    {
        var exception = new InvalidOperationException("The main form failed.");
        var stopException = new TimeoutException("The service did not stop.");
        var builder = CreateBuilder();
        builder.Services.AddHostedService(_ => new FailingToStopService(stopException));
        using var app = builder.Build();
        _mainForm.WhileOpen = () => throw exception;

        var thrown = Assert.Throws<AggregateException>(() => app.Run());

        Assert.Same(exception, thrown.InnerExceptions[0]);
        Assert.Contains(stopException, thrown.Flatten().InnerExceptions);
    }

    [Fact]
    public void Run_BackgroundServiceFailedAndTheHostFailsToStop_ThrowsTheBackgroundServiceException()
    {
        var exception = new InvalidOperationException("It failed.");
        var builder = CreateBuilder();
        builder.Services.AddHostedService(_ => new EndingService(FailAsync(exception)));
        builder.Services.AddHostedService(_ => new FailingToStopService(new TimeoutException("The service did not stop.")));
        using var app = builder.Build();

        var thrown = Assert.Throws<InvalidOperationException>(() => app.Run());

        Assert.Same(exception, thrown);
    }

    [Fact]
    public async Task ThrowIfBackgroundServiceFailed_OneFailed_ThrowsItsException()
    {
        var exception = new InvalidOperationException("It failed.");
        using var services = await StartAsync(new EndingService(Task.FromException(exception)));

        var thrown = Assert.Throws<InvalidOperationException>(() => BravoApplication.ThrowIfBackgroundServiceFailed(services));

        Assert.Same(exception, thrown);
    }

    [Fact]
    public async Task ThrowIfBackgroundServiceFailed_SeveralFailed_ThrowsTheirExceptionsTogether()
    {
        var first = new InvalidOperationException("The first failed.");
        var second = new TimeoutException("The second failed.");
        using var services = await StartAsync(
            new EndingService(Task.FromException(first)),
            new EndingService(Task.CompletedTask),
            new EndingService(Task.FromException(second)));

        var thrown = Assert.Throws<AggregateException>(() => BravoApplication.ThrowIfBackgroundServiceFailed(services));

        Assert.Equal<Exception>([first, second], thrown.InnerExceptions);
    }

    [Fact]
    public async Task ThrowIfBackgroundServiceFailed_ServicesEndedOrCanceled_DoesNothing()
    {
        using var services = await StartAsync(
            new EndingService(Task.CompletedTask),
            new EndingService(Task.FromCanceled(new CancellationToken(canceled: true))));

        BravoApplication.ThrowIfBackgroundServiceFailed(services);
    }

    private BravoApplicationBuilder CreateBuilder(BravoApplicationOptions? options = null)
    {
        var builder = TestHost.CreateBuilder(_appData, options);
        builder.Logging.AddProvider(_logs);
        builder.Services.AddSingleton<IMainForm>(_mainForm);

        return builder;
    }

    private static async Task FailAsync(Exception exception)
    {
        // Yield so that the failure happens off the thread that starts the host, as it would in a real hosted
        // service.
        await Task.Yield();
        throw exception;
    }

    private static async Task<ServiceProvider> StartAsync(params BackgroundService[] backgroundServices)
    {
        var collection = new ServiceCollection();
        foreach (var service in backgroundServices)
        {
            collection.AddSingleton<IHostedService>(service);
        }

        var services = collection.BuildServiceProvider();
        foreach (var service in services.GetServices<IHostedService>().Cast<BackgroundService>().ToList())
        {
            await service.StartAsync(TestContext.Current.CancellationToken);

            // Wait for the work to finish, as it would have by the time the host stops.
            await Task.WhenAny(service.ExecuteTask!);
        }

        return services;
    }

    private sealed class EndingService(Task end) : BackgroundService
    {
        private readonly Task _end = end;

        protected override Task ExecuteAsync(CancellationToken stoppingToken)
        {
            return _end;
        }
    }

    // A hosted service whose StartAsync completes only when the host stops, which can happen when the server
    // starts.
    private sealed class SlowStartingService : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            return Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class FailingToStopService(Exception exception) : IHostedService
    {
        private readonly Exception _exception = exception;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.FromException(_exception);
        }
    }

    // Requests that the host stop as soon as all hosted services have started, before the main form is shown.
    private sealed class StoppingService(IHostApplicationLifetime lifetime) : IHostedLifecycleService
    {
        private readonly IHostApplicationLifetime _lifetime = lifetime;

        public Task StartingAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task StartedAsync(CancellationToken cancellationToken)
        {
            _lifetime.StopApplication();
            return Task.CompletedTask;
        }

        public Task StoppingAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        public Task StoppedAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
