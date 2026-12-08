using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Events;
using Bravo.Api.Tests;
using Bravo.Core.Activation;
using Bravo.Core.Tabular;
using Bravo.Desktop.Hosting;
using Bravo.Desktop.Logging;
using Bravo.Desktop.Tests.Logging;
using Bravo.Desktop.Tests.Network;
using Bravo.Platform.Windows.Activation;
using Bravo.Platform.Windows.Settings;
using Bravo.Platform.Windows.Tests.Activation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Bravo.Desktop.Tests.Hosting;

[Collection(nameof(ProcessNetworkDefaults))]
public sealed class BravoApplicationRunTests : IDisposable
{
    // How long a test waits for a redirected activation to reach the main form.
    private static readonly TimeSpan s_activationTimeout = TimeSpan.FromSeconds(30);

    private readonly ProcessNetworkDefaultsScope _networkDefaults = new();
    private readonly TemporaryDirectory _appData = new();
    private readonly FakeMainForm _mainForm = new();
    private readonly RecordingLoggerProvider _logs = new();

    public void Dispose()
    {
        _networkDefaults.Dispose();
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

    // The main form returns the exit code for the WebView2 failure that closed it.
    [Fact]
    public void Run_MainFormReturnsAnExitCode_ReturnsItAndLogsIt()
    {
        using var app = CreateBuilder().Build();
        _mainForm.ExitCode = ExitCode.WebViewFailed;
        _mainForm.WhileOpen = _mainForm.Close;

        var exitCode = app.Run();

        Assert.Equal(ExitCode.WebViewFailed, exitCode);
        var ended = Assert.Single(_logs.Records, record => IsFromTheApplication(record, eventId: 3));
        Assert.Equal("Bravo exited with exit code 4.", ended.Message);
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
    public async Task Run_WhileTheMainFormIsOpen_TheDispatcherReachesIt()
    {
        using var app = CreateBuilder().Build();
        var dispatcher = app.Services.GetRequiredService<MainFormDispatcher>();
        Task<string?>? invoking = null;
        _mainForm.WhileOpen = () =>
        {
            invoking = dispatcher.InvokeAsync(_ => "invoked", CancellationToken.None);
            _mainForm.Close();
        };

        app.Run();

        Assert.NotNull(invoking);
        Assert.Equal("invoked", await invoking);
    }

    [Fact]
    public async Task Run_MainFormClosed_DetachesItFromTheDispatcher()
    {
        using var app = CreateBuilder().Build();
        var dispatcher = app.Services.GetRequiredService<MainFormDispatcher>();
        _mainForm.WhileOpen = _mainForm.Close;
        app.Run();

        var result = await dispatcher.InvokeAsync(_ => "invoked", TestContext.Current.CancellationToken);

        Assert.Null(result);
    }

    // The web UI answers an activation with a request for the model of its server, which the host refuses for a
    // server that it hasn't recorded.
    [Fact]
    public void Run_ActivationArgumentsOfThisStart_AreRecordedAndThenPublishedToTheWebUI()
    {
        var arguments = new AppActivationArguments { ServerName = "localhost:12345", DatabaseName = "db" };
        var options = new BravoApplicationOptions { EnvironmentName = Environments.Development, ActivationArguments = arguments };
        var events = Substitute.For<IHostEventPublisher>();
        var builder = CreateBuilder(options);
        builder.Services.AddSingleton(events);
        using var app = builder.Build();
        var activatedServers = app.Services.GetRequiredService<ActivatedServers>();
        var isRecorded = false;
        events.When(publisher => publisher.PublishActivation(Arg.Any<AppActivationArguments>()))
            .Do(_ => isRecorded = activatedServers.Contains("localhost:12345", "db"));
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        events.Received(1).PublishActivation(arguments);
        Assert.True(isRecorded);
    }

    [Fact]
    public void Run_ActivationRedirectedWhileTheMainFormIsOpen_IsRecordedPublishedAndBringsTheFormForward()
    {
        using var registered = new RegisteredAppInstance();
        var events = Substitute.For<IHostEventPublisher>();
        var builder = CreateBuilder(instance: registered.Instance);
        builder.Services.AddSingleton(events);
        using var app = builder.Build();
        var activatedServers = app.Services.GetRequiredService<ActivatedServers>();
        var isRecorded = false;
        events.When(publisher => publisher.PublishActivation(Arg.Any<AppActivationArguments>()))
            .Do(_ => isRecorded = activatedServers.Contains("localhost:12345", "db"));
        var arguments = new AppActivationArguments { ServerName = "localhost:12345", DatabaseName = "db" };
        _mainForm.WhileOpen = () =>
        {
            Redirect(registered.Instance.Key, arguments);
            SpinWait.SpinUntil(() => _mainForm.ForegroundRequests == 1, s_activationTimeout);
            _mainForm.Close();
        };

        app.Run();

        Assert.Equal(1, _mainForm.ForegroundRequests);
        events.Received(1).PublishActivation(Arg.Is<AppActivationArguments>(
            activation => activation.ServerName == "localhost:12345" && activation.DatabaseName == "db"));
        Assert.True(isRecorded);
    }

    // The web UI gets the activation of this start first, then the activations that other starts redirected
    // while this one was starting.
    [Fact]
    public void Run_ActivationRedirectedBeforeTheMainFormIsShown_IsPublishedAfterThisStartsActivation()
    {
        using var registered = new RegisteredAppInstance();
        var thisStart = new AppActivationArguments { ServerName = "this start" };
        var options = new BravoApplicationOptions { EnvironmentName = Environments.Development, ActivationArguments = thisStart };
        var events = Substitute.For<IHostEventPublisher>();
        var builder = CreateBuilder(options, registered.Instance);
        builder.Services.AddSingleton(events);
        using var app = builder.Build();
        Redirect(registered.Instance.Key, new AppActivationArguments { ServerName = "redirected" });
        _mainForm.WhileOpen = () =>
        {
            SpinWait.SpinUntil(() => _mainForm.ForegroundRequests == 1, s_activationTimeout);
            _mainForm.Close();
        };

        app.Run();

        Received.InOrder(() =>
        {
            events.PublishActivation(thisStart);
            events.PublishActivation(Arg.Is<AppActivationArguments>(activation => activation.ServerName == "redirected"));
        });
    }

    [Fact]
    public void Run_MainFormClosed_NoLongerHandlesRedirectedActivations()
    {
        using var registered = new RegisteredAppInstance();
        var events = Substitute.For<IHostEventPublisher>();
        var builder = CreateBuilder(instance: registered.Instance);
        builder.Services.AddSingleton(events);
        using var app = builder.Build();
        _mainForm.WhileOpen = _mainForm.Close;
        app.Run();
        events.ClearReceivedCalls();

        Redirect(registered.Instance.Key, new AppActivationArguments { ServerName = "too late" });

        // Without a handler, the activation waits for one, and this handler gets it. If the handler of Run were
        // still there, the instance would have called it, and before this one.
        using var handled = new ManualResetEventSlim();
        registered.Instance.Activated += (_, _) => handled.Set();
        Assert.True(handled.Wait(s_activationTimeout, TestContext.Current.CancellationToken));
        events.DidNotReceiveWithAnyArgs().PublishActivation(default!);
        Assert.Equal(0, _mainForm.ForegroundRequests);
    }

    [Fact]
    public void Run_SettingsFileCannotBeRead_PublishesSettingsReadFailedToTheWebUI()
    {
        File.WriteAllText(_appData.Combine("usersettings.json"), "not JSON");
        var events = Substitute.For<IHostEventPublisher>();
        var builder = CreateBuilder();
        builder.Services.AddSingleton(events);
        using var app = builder.Build();
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        events.Received(1).PublishSettingsReadFailed();
    }

    [Fact]
    public void Run_NoSettingsFile_DoesNotPublishSettingsReadFailed()
    {
        var events = Substitute.For<IHostEventPublisher>();
        var builder = CreateBuilder();
        builder.Services.AddSingleton(events);
        using var app = builder.Build();
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        events.DidNotReceive().PublishSettingsReadFailed();
    }

    // The settings file is read at startup, outside any request, so the warning gets the startup trace ID.
    [Fact]
    public void Run_SettingsFileCannotBeRead_LogsAWarningWithTheTraceIdOfTheStartupRecords()
    {
        File.WriteAllText(_appData.Combine("usersettings.json"), "not JSON");
        using var app = CreateBuilder().Build();
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        var warning = Assert.Single(_logs.Records, record => record.Category == typeof(FileUserSettingsStore).FullName);
        var started = Assert.Single(_logs.Records, record => IsFromTheApplication(record, eventId: 1));
        Assert.Equal((LogLevel.Warning, 1), (warning.Level, warning.EventId.Id));
        Assert.NotNull(started.TraceId);
        Assert.Equal(started.TraceId, warning.TraceId);
    }

    // The text names the registry key, so that the administrator who helps the user knows where to look.
    [Fact]
    public void GetPoliciesUnreadableMessage_KeyName_SaysThatTheApplicationCannotStartAndNamesTheKey()
    {
        const string KeyName = @"HKEY_LOCAL_MACHINE\Software\Policies\SQLBI\Bravo\OptionSettings";

        var message = BravoApplication.GetPoliciesUnreadableMessage(KeyName);

        Assert.StartsWith("Bravo for Power BI can't start", message, StringComparison.Ordinal);
        Assert.Contains(KeyName, message, StringComparison.Ordinal);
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

    [Fact]
    public void Run_LogFileCreated_LogsItsPathAtStartup()
    {
        using var app = CreateBuilder().Build();
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        var logFilePath = app.Services.GetRequiredService<FileLoggerProvider>().LogFilePath;
        var started = Assert.Single(_logs.Records, record => IsFromTheApplication(record, eventId: 1));
        Assert.EndsWith($"Log file: {logFilePath}.", started.Message, StringComparison.Ordinal);
    }

    // A file already has the log directory path, so the directory can't be created.
    [Fact]
    public void Run_LogFileNotCreated_LogsAWarningWithTheTraceIdOfTheStartupRecords()
    {
        File.WriteAllText(_appData.Combine("Logs"), "Not a directory.");
        using var app = CreateBuilder().Build();
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        var warning = Assert.Single(_logs.Records, record => IsFromTheApplication(record, eventId: 4));
        var started = Assert.Single(_logs.Records, record => IsFromTheApplication(record, eventId: 1));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.IsType<IOException>(warning.Exception, exactMatch: false);
        Assert.NotNull(started.TraceId);
        Assert.Equal(started.TraceId, warning.TraceId);
        Assert.EndsWith("Log file: none.", started.Message, StringComparison.Ordinal);
    }

    // The logger providers are created while the host is built, so a provider that fails then logs under the
    // startup trace.
    [Fact]
    public void Build_WhileTheHostIsBuilt_TheStartupTraceIsCurrentAndEndsWithTheBuild()
    {
        string? traceIdDuringBuild = null;
        var builder = CreateBuilder();
        builder.Services.AddSingleton<ILoggerProvider>(_ =>
        {
            traceIdDuringBuild = Activity.Current?.TraceId.ToHexString();
            return NullLoggerProvider.Instance;
        });

        using var app = builder.Build();
        var activityAfterBuild = Activity.Current;
        _mainForm.WhileOpen = _mainForm.Close;
        app.Run();

        var started = Assert.Single(_logs.Records, record => IsFromTheApplication(record, eventId: 1));
        Assert.NotNull(traceIdDuringBuild);
        Assert.Equal(traceIdDuringBuild, started.TraceId);
        Assert.Null(activityAfterBuild);
    }

    [Fact]
    public void Build_WriteToTheLogFileFails_LogsAWarning()
    {
        using var app = CreateBuilder().Build();
        var logFilePath = app.Services.GetRequiredService<FileLoggerProvider>().LogFilePath!;
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Bravo.Desktop.Tests.Hosting");

        using (LogFile.Lock(logFilePath))
        {
            logger.Log(LogLevel.Warning, default, "Not written to the file.", null, (state, _) => state);
        }

        var warning = Assert.Single(_logs.Records, record => IsFromTheApplication(record, eventId: 5));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.IsType<IOException>(warning.Exception, exactMatch: false);
    }

    // The startup activity ends before the host starts. Otherwise, every request and hosted service would
    // inherit its trace ID.
    [Fact]
    public void Run_HostedService_DoesNotInheritTheTraceIdOfTheStartupRecords()
    {
        var builder = CreateBuilder();
        builder.Services.AddHostedService<LoggingService>();
        using var app = builder.Build();
        _mainForm.WhileOpen = _mainForm.Close;

        app.Run();

        var fromService = Assert.Single(_logs.Records, record => record.Category.EndsWith(nameof(LoggingService), StringComparison.Ordinal));
        Assert.Null(fromService.TraceId);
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

    // Redirects an activation to the instance that registered the key, as another start of the application does.
    private static void Redirect(string key, AppActivationArguments arguments)
    {
        using var instance = AppInstance.FindOrRegisterForKey(key);
        Assert.False(instance.IsCurrent);
        Assert.True(instance.RedirectActivationToAsync(arguments).GetAwaiter().GetResult());
    }

    private BravoApplicationBuilder CreateBuilder(BravoApplicationOptions? options = null, AppInstance? instance = null)
    {
        var builder = TestHost.CreateBuilder(_appData, options, instance);
        builder.Logging.AddProvider(_logs);
        builder.Services.AddSingleton<IMainForm>(_mainForm);

        return builder;
    }

    private static bool IsFromTheApplication(RecordedLog record, int eventId)
    {
        return record.Category == typeof(BravoApplication).FullName && record.EventId.Id == eventId;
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

    private sealed class LoggingService(ILogger<LoggingService> logger) : IHostedService
    {
        private readonly ILogger<LoggingService> _logger = logger;

        public Task StartAsync(CancellationToken cancellationToken)
        {
            _logger.Log(LogLevel.Warning, default, "The service started.", null, (state, _) => state);
            return Task.CompletedTask;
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
