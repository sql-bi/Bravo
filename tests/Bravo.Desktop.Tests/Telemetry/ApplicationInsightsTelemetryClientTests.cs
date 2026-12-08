using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Tests;
using Bravo.Core.Hosting;
using Bravo.Core.Policies;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Desktop.Telemetry;
using Bravo.Desktop.Tests.Hosting;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Xunit;

namespace Bravo.Desktop.Tests.Telemetry;

/// <summary>
/// Tests the telemetry client with the Application Insights SDK. The SDK sends to a
/// <see cref="TestIngestion"/> on the loopback address.
/// </summary>
public sealed class ApplicationInsightsTelemetryClientTests : IDisposable
{
    // For a test whose pipeline is a substitute. Nothing is sent to this address.
    private static readonly string s_loopbackConnectionString =
        TelemetryOptions.CreateDevelopmentConnectionString("http://127.0.0.1:9");

    // Names that only these tests use, so that a test can search a request body for them.
    private static readonly PersonalDataRedactor s_redactor = new(@"C:\Users\canary-user", "canary-user", "CANARY-PC");

    private readonly TemporaryDirectory _appData = new();
    private readonly InMemoryUserSettingsStore _settings = new();
    private readonly RecordingLoggerProvider _logs = new();
    private readonly LoggerFactory _loggerFactory;
    private readonly TelemetryCommonProperties _properties;

    public ApplicationInsightsTelemetryClientTests()
    {
        _loggerFactory = new LoggerFactory([_logs]);
        _properties = TelemetryCommonProperties.Create(
            TestHost.CreateEnvironment(_appData),
            new TelemetrySession("session-of-the-test"),
            InstallationContext.PerUser,
            "131.0.2903.70");
    }

    private string StorageDirectory => _appData.Combine("Telemetry");

    private string StoredItemPath => Path.Combine(StorageDirectory, "stored.trn");

    public void Dispose()
    {
        _loggerFactory.Dispose();
        _appData.Dispose();
    }

    [Fact]
    public async Task TrackException_TelemetryEnabled_SendsTheExceptionWithTheCommonProperties()
    {
        await using var ingestion = new TestIngestion();
        using var client = await StartAsync(ingestion.ConnectionString);

        client.TrackException(Throw(new InvalidOperationException("Something failed.")));

        var item = await ingestion.WaitForItemAsync();
        var tags = item.GetProperty("tags");
        Assert.Equal(_properties.UserId, tags.GetProperty("ai.user.id").GetString());
        Assert.Equal("session-of-the-test", tags.GetProperty("ai.session.id").GetString());
        Assert.Equal(TestHost.Version, tags.GetProperty("ai.application.ver").GetString());
        Assert.Equal(Environment.OSVersion.ToString(), tags.GetProperty("ai.device.osVersion").GetString());
        var data = item.GetProperty("data").GetProperty("baseData");
        Assert.Equal("PerUser", data.GetProperty("properties").GetProperty("InstallScope").GetString());
        var exception = Assert.Single(data.GetProperty("exceptions").EnumerateArray());
        Assert.Equal("System.InvalidOperationException", exception.GetProperty("typeName").GetString());
        Assert.Equal("Something failed.", exception.GetProperty("message").GetString());
        Assert.Equal(nameof(Throw), exception.GetProperty("parsedStack")[0].GetProperty("method").GetString()!.Split('.')[^1]);
    }

    // The SDK sends the host name in whichever of the two tags is left empty, so both have the hash.
    [Fact]
    public async Task TrackException_AnyException_SendsOnlyAHashOfTheComputerName()
    {
        await using var ingestion = new TestIngestion();
        using var client = await StartAsync(ingestion.ConnectionString);

        client.TrackException(new InvalidOperationException("Something failed."));

        var tags = (await ingestion.WaitForItemAsync()).GetProperty("tags");
        Assert.Equal(_properties.RoleInstance, tags.GetProperty("ai.cloud.roleInstance").GetString());
        Assert.Equal(_properties.RoleInstance, tags.GetProperty("ai.internal.nodeName").GetString());
        Assert.DoesNotContain(Environment.MachineName, Assert.Single(ingestion.Bodies), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TrackException_MessageWithPersonalData_SendsNoneOfIt()
    {
        await using var ingestion = new TestIngestion();
        using var client = await StartAsync(ingestion.ConnectionString);
        const string Message = @"Login failed for <pii>secret-canary</pii> as canary-user on CANARY-PC in C:\Users\canary-user\model.pbix.";

        client.TrackException(new InvalidOperationException("Outer.", new IOException(Message)));

        await ingestion.WaitForItemAsync();
        var body = Assert.Single(ingestion.Bodies);
        Assert.DoesNotContain("secret-canary", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("canary-user", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CANARY-PC", body, StringComparison.OrdinalIgnoreCase);
    }

    // The telemetry item and the log records of an operation have the same trace ID, so that one can be found
    // from the other.
    [Fact]
    public async Task TrackException_ActivityIsCurrent_SendsItsTraceIdAsTheOperationId()
    {
        await using var ingestion = new TestIngestion();
        using var client = await StartAsync(ingestion.ConnectionString);
        using var activity = new Activity("Bravo.Tests").SetIdFormat(ActivityIdFormat.W3C).Start();

        client.TrackException(new InvalidOperationException("Something failed."));

        var tags = (await ingestion.WaitForItemAsync()).GetProperty("tags");
        Assert.Equal(activity.TraceId.ToHexString(), tags.GetProperty("ai.operation.id").GetString());
    }

    // The runtime ends the process when the handler of unhandled exceptions returns, so the exception must have
    // been sent by the time the method returns. An exception on the UI thread reaches the handler after the
    // application has stopped the host.
    [Fact]
    public async Task TrackUnhandledException_AfterHostStopped_SendsExceptionAsUnhandledBeforeItReturns()
    {
        await using var ingestion = new TestIngestion();
        using var client = await StartAsync(ingestion.ConnectionString);
        await client.StoppedAsync(TestContext.Current.CancellationToken);

        client.TrackUnhandledException(new InvalidOperationException("It crashed."));

        Assert.Single(ingestion.Bodies);
        var item = await ingestion.WaitForItemAsync();
        Assert.Equal("It crashed.", GetMessage(item));
        var properties = item.GetProperty("data").GetProperty("baseData").GetProperty("properties");
        Assert.Equal("Unhandled", properties.GetProperty("ExceptionKind").GetString());
        Assert.Equal("PerUser", properties.GetProperty("InstallScope").GetString());
    }

    [Fact]
    public async Task TrackUnhandledException_TelemetryDisabled_SendsNothing()
    {
        await using var ingestion = new TestIngestion();
        await SetTelemetryEnabledAsync(false);
        using var client = await StartAsync(ingestion.ConnectionString);

        client.TrackUnhandledException(new InvalidOperationException("It crashed."));

        Assert.Empty(ingestion.Bodies);
        Assert.False(Directory.Exists(StorageDirectory));
    }

    [Fact]
    public async Task StartingAsync_NoConnectionString_SendsNothingAndLogsTheReason()
    {
        using var client = await StartAsync(connectionString: null);

        client.TrackException(new InvalidOperationException("Something failed."));

        var record = Assert.Single(_logs.Records);
        Assert.Equal((LogLevel.Information, 3), (record.Level, record.EventId.Id));
        Assert.False(Directory.Exists(StorageDirectory));
    }

    // In the first case, the policy disables telemetry although the user setting enables it.
    [Theory]
    [InlineData(false, true, "Telemetry is disabled. Set by policy: True.")]
    [InlineData(null, false, "Telemetry is disabled. Set by policy: False.")]
    public async Task StartingAsync_PolicyOrUserSettingDisablesTelemetry_SendsNothingAndDeletesTheStoredItems(
        bool? policy,
        bool setting,
        string expectedMessage)
    {
        await using var ingestion = new TestIngestion();
        await SetTelemetryEnabledAsync(setting);
        CreateStoredItem();
        var client = await StartAsync(ingestion.ConnectionString, new ApplicationPolicies { TelemetryEnabled = policy });

        client.TrackException(new InvalidOperationException("Something failed."));
        await client.StoppedAsync(TestContext.Current.CancellationToken);
        client.Dispose();

        Assert.Empty(ingestion.Bodies);
        Assert.False(Directory.Exists(StorageDirectory));
        var record = Assert.Single(_logs.Records);
        Assert.Equal((2, expectedMessage), (record.EventId.Id, record.Message));
    }

    [Fact]
    public async Task StartingAsync_PolicyEnablesTelemetry_OverridesTheUserSetting()
    {
        await using var ingestion = new TestIngestion();
        await SetTelemetryEnabledAsync(false);
        using var client = await StartAsync(ingestion.ConnectionString, new ApplicationPolicies { TelemetryEnabled = true });

        client.TrackException(new InvalidOperationException("Something failed."));

        await ingestion.WaitForItemAsync();
        var record = Assert.Single(_logs.Records);
        Assert.Equal((1, "Telemetry is enabled. Set by policy: True."), (record.EventId.Id, record.Message));
    }

    [Fact]
    public async Task SettingsChanged_TelemetryDisabled_StopsSendingAndDeletesTheStoredItems()
    {
        await using var ingestion = new TestIngestion();
        var client = await StartAsync(ingestion.ConnectionString);
        CreateStoredItem();

        await SetTelemetryEnabledAsync(false);
        client.TrackException(new InvalidOperationException("Not sent."));
        await client.StoppedAsync(TestContext.Current.CancellationToken);
        client.Dispose();

        Assert.Empty(ingestion.Bodies);
        Assert.False(Directory.Exists(StorageDirectory));
        Assert.Equal([1, 2], _logs.Records.Select(record => record.EventId.Id));
    }

    [Fact]
    public async Task SettingsChanged_TelemetryEnabled_StartsSending()
    {
        await using var ingestion = new TestIngestion();
        await SetTelemetryEnabledAsync(false);
        using var client = await StartAsync(ingestion.ConnectionString);

        client.TrackException(new InvalidOperationException("Not sent."));
        await SetTelemetryEnabledAsync(true);
        client.TrackException(new InvalidOperationException("Sent."));

        Assert.Equal("Sent.", GetMessage(await ingestion.WaitForItemAsync()));
    }

    [Fact]
    public async Task SettingsChanged_AnotherSetting_ChangesNothing()
    {
        await using var ingestion = new TestIngestion();
        using var client = await StartAsync(ingestion.ConnectionString);

        await _settings.SaveAsync(_settings.Current with { Theme = Theme.Dark }, TestContext.Current.CancellationToken);

        var record = Assert.Single(_logs.Records);
        Assert.Equal((1, "Telemetry is enabled. Set by policy: False."), (record.EventId.Id, record.Message));
    }

    // On .NET, the telemetry channel stores nothing when the process exits. The client therefore stores the
    // items that it couldn't send when the host has stopped. A later run's channel sends them when it chooses:
    // when it starts, it can move a stored item to its memory buffer and send it only after its next
    // transmission. So the test checks that the item is stored, not when it's sent again.
    [Fact]
    public async Task StoppedAsync_EndpointIsUnavailable_StoresTheExceptionForTheNextRun()
    {
        using var channelEvents = new TelemetryChannelEvents();
        await using var ingestion = new TestIngestion { IsUnavailable = true };
        var client = await StartAsync(ingestion.ConnectionString);
        client.TrackException(new InvalidOperationException("Stored."));

        await client.StoppedAsync(TestContext.Current.CancellationToken);
        client.Dispose();

        await WaitForStoredItemAsync(ingestion, channelEvents);
    }

    // A host that fails to start is disposed without being stopped. The items that couldn't be sent are stored
    // all the same.
    [Fact]
    public async Task Dispose_HostNotStopped_StoresTheExceptionForTheNextRun()
    {
        using var channelEvents = new TelemetryChannelEvents();
        await using var ingestion = new TestIngestion { IsUnavailable = true };
        var client = await StartAsync(ingestion.ConnectionString);
        client.TrackException(new InvalidOperationException("Stored."));

        client.Dispose();

        await WaitForStoredItemAsync(ingestion, channelEvents);
    }

    // A settings change that was already being handled when the host stopped must not dispose the pipeline,
    // because StoppedAsync is still flushing it.
    [Fact]
    public async Task SettingsChanged_TelemetryDisabledWhileStopping_DoesNotDisposeThePipelineBeingFlushed()
    {
        var flush = new TaskCompletionSource<bool>();
        var pipeline = Substitute.For<ITelemetryPipeline>();
        pipeline.FlushAsync(Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(flush.Task);
        using var client = await StartAsync(s_loopbackConnectionString, pipeline: pipeline, settings: new LateSettingsStore(_settings));

        var stopping = client.StoppedAsync(TestContext.Current.CancellationToken);
        await SetTelemetryEnabledAsync(false);
        flush.SetResult(true);
        await stopping;

        pipeline.DidNotReceive().Dispose();
    }

    // The settings store can raise Changed for two saves on two threads. The handler of the first save must not
    // apply a value that it read before the second save.
    [Fact]
    public async Task SettingsChanged_SavesOnTwoThreads_AppliesTheLatestSetting()
    {
        var settings = new BlockingSettingsStore(_settings);
        var pipeline = Substitute.For<ITelemetryPipeline>();
        using var client = await StartAsync(s_loopbackConnectionString, pipeline: pipeline, settings: settings);

        // The handler of the first save reads the settings and then waits, while a second save on another
        // thread enables telemetry again.
        settings.BlockNextRead();
        var first = Task.Run(() => SetTelemetryEnabledAsync(false), TestContext.Current.CancellationToken);
        await settings.ReadStarted.WaitAsync(TestContext.Current.CancellationToken);
        var second = Task.Run(() => SetTelemetryEnabledAsync(true), TestContext.Current.CancellationToken);
        await Task.WhenAny(second, Task.Delay(TimeSpan.FromMilliseconds(250), TestContext.Current.CancellationToken));
        settings.Unblock();
        await Task.WhenAll(first, second);

        client.TrackException(new InvalidOperationException("Something failed."));

        pipeline.ReceivedWithAnyArgs(1).TrackException(default!, default!, default);
    }

    // The hosted services share the host shutdown timeout. When the others have used it up, the token is
    // already canceled, and the flush must still run.
    [Fact]
    public async Task StoppedAsync_ShutdownTokenIsCanceled_StillFlushes()
    {
        var pipeline = Substitute.For<ITelemetryPipeline>();
        pipeline.FlushAsync(Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(true);
        using var client = await StartAsync(s_loopbackConnectionString, pipeline: pipeline);

        await client.StoppedAsync(new CancellationToken(canceled: true));

        await pipeline.Received(1).FlushAsync(
            Arg.Any<TimeSpan>(),
            Arg.Is<CancellationToken>(token => !token.IsCancellationRequested));
    }

    // Telemetry is optional. A failure to start it must not stop the host from starting.
    [Fact]
    public async Task StartingAsync_PipelineCannotBeCreated_LogsAWarningAndSendsNothing()
    {
        using var client = await StartAsync(
            s_loopbackConnectionString,
            createPipeline: () => throw new InvalidOperationException("The SDK failed."));

        client.TrackException(new InvalidOperationException("Something failed."));

        var record = Assert.Single(_logs.Records);
        Assert.Equal((LogLevel.Warning, 4), (record.Level, record.EventId.Id));
        Assert.Equal("The SDK failed.", record.Exception?.Message);
    }

    // In a release build, the Event Log provider throws to the code that logs when it can't write an entry.
    [Fact]
    public async Task TrackException_PipelineAndLoggerFail_DoesNotThrow()
    {
        var pipeline = Substitute.For<ITelemetryPipeline>();
        pipeline.FlushAsync(Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>()).Returns(true);
        pipeline.WhenForAnyArgs(substitute => substitute.TrackException(default!, default!, default))
            .Throw(new InvalidOperationException("The SDK failed."));
        using var client = await StartAsync(s_loopbackConnectionString, pipeline: pipeline, logger: new FailingWarningLogger());

        var exception = Record.Exception(() => client.TrackException(new InvalidOperationException("Something failed.")));

        Assert.Null(exception);
    }

    // The user disabled telemetry, so the items that were waiting must never be sent, even if they couldn't
    // be deleted at that moment.
    [Fact]
    public async Task SettingsChanged_TelemetryEnabledAfterStorageCouldNotBeDeleted_DeletesTheStoredItemsFirst()
    {
        string[] storedWhenCreated = [];
        var pipeline = Substitute.For<ITelemetryPipeline>();
        using var client = await StartAsync(s_loopbackConnectionString, createPipeline: () =>
        {
            storedWhenCreated = Directory.Exists(StorageDirectory) ? Directory.GetFiles(StorageDirectory) : [];
            return pipeline;
        });
        CreateStoredItem();

        // The file is open in another handle, so the storage directory can't be deleted.
        using (File.Open(StoredItemPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await SetTelemetryEnabledAsync(false);
        }

        Assert.True(File.Exists(StoredItemPath));
        await SetTelemetryEnabledAsync(true);

        Assert.Empty(storedWhenCreated);
        Assert.Equal([1, 2, 5, 1], _logs.Records.Select(record => record.EventId.Id));
    }

    private static Exception Throw(Exception exception)
    {
        try
        {
            throw exception;
        }
        catch (Exception caught)
        {
            return caught;
        }
    }

    private static string? GetMessage(JsonElement item)
    {
        var data = item.GetProperty("data").GetProperty("baseData");

        return data.GetProperty("exceptions")[0].GetProperty("message").GetString();
    }

    // The client uses the Application Insights SDK unless the test provides a pipeline or a function that
    // creates one.
    private async Task<ApplicationInsightsTelemetryClient> StartAsync(
        string? connectionString,
        ApplicationPolicies? policies = null,
        ITelemetryPipeline? pipeline = null,
        IUserSettingsStore? settings = null,
        Func<ITelemetryPipeline>? createPipeline = null,
        ILogger<ApplicationInsightsTelemetryClient>? logger = null)
    {
        var options = new TelemetryOptions { ConnectionString = connectionString, StorageDirectory = StorageDirectory };
        var client = new ApplicationInsightsTelemetryClient(
            Microsoft.Extensions.Options.Options.Create(options),
            _properties,
            policies ?? ApplicationPolicies.None,
            settings ?? _settings,
            logger ?? _loggerFactory.CreateLogger<ApplicationInsightsTelemetryClient>(),
            createPipeline ?? (() => pipeline ?? TelemetryPipeline.Create(connectionString!, StorageDirectory)),
            () => s_redactor);
        await client.StartingAsync(TestContext.Current.CancellationToken);

        return client;
    }

    private Task SetTelemetryEnabledAsync(bool enabled)
    {
        return _settings.SaveAsync(_settings.Current with { TelemetryEnabled = enabled }, TestContext.Current.CancellationToken);
    }

    // The flush completes when the endpoint has answered. When the answer is an error, the SDK stores the item
    // in a continuation of its own, which can run a little after the flush has completed. It writes a .tmp file
    // and renames it to .trn when the item is complete, and a later channel sends only .trn files.
    //
    // The test has failed only on a CI runner, never on a developer PC, so its failure message says what the
    // channel did and which proxy the process uses for the endpoint.
    private async Task WaitForStoredItemAsync(TestIngestion ingestion, TelemetryChannelEvents channelEvents)
    {
        var timeout = TimeSpan.FromSeconds(5);
        var start = Stopwatch.GetTimestamp();
        while (Directory.GetFiles(StorageDirectory, "*.trn").Length == 0)
        {
            if (Stopwatch.GetElapsedTime(start) >= timeout)
            {
                var endpoint = new Uri(ingestion.Origin);
                var proxy = HttpClient.DefaultProxy.GetProxy(endpoint)?.ToString() ?? "none";
                Assert.Fail(
                    $"No item was stored in the storage directory. Files: [{string.Join(", ", Directory.GetFiles(StorageDirectory).Select(Path.GetFileName))}]. " +
                    $"Requests accepted by the endpoint: {ingestion.Bodies.Count}. Proxy for {endpoint}: {proxy}. " +
                    $"Channel events: {channelEvents}");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }
    }

    // Records the events of the Application Insights channel while a test runs. The events of tests that run at the
    // same time are recorded too.
    private sealed class TelemetryChannelEvents : EventListener
    {
        private readonly ConcurrentQueue<string> _events = new();

        public override string ToString()
        {
            return string.Join(" | ", _events);
        }

        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name.StartsWith("Microsoft-ApplicationInsights", StringComparison.Ordinal))
            {
                EnableEvents(eventSource, EventLevel.Verbose);
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            _events.Enqueue($"{eventData.EventName}: {string.Join("; ", eventData.Payload ?? [])}");
        }
    }

    // Creates a file in the storage directory, as an earlier run that couldn't send an item does.
    private void CreateStoredItem()
    {
        Directory.CreateDirectory(StorageDirectory);
        File.WriteAllText(StoredItemPath, "stored by an earlier run");
    }

    // A logger that fails for a warning or an error, as a logger provider that can't write its entry does.
    private sealed class FailingWarningLogger : ILogger<ApplicationInsightsTelemetryClient>
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Warning)
            {
                throw new InvalidOperationException("The log entry couldn't be written.");
            }
        }
    }
}
