using System;
using System.Diagnostics;
using System.Linq;
using Bravo.Desktop.Tests.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Bravo.Desktop.Tests.Logging;

public sealed class EventLogTests
{
    // Organizations collect these entries with their own tools, so the log, the event source, and the event ID
    // must not change.
    [Fact]
    public void Log_WarningInAReleaseBuild_IsWrittenToTheApplicationEventLogWithItsTraceId()
    {
        Assert.SkipUnless(
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true",
            "The test writes to the Windows Event Log, so it runs only on a GitHub Actions runner.");

        var message = $"Bravo.Tests.{Guid.NewGuid():N}";
        using var appData = new TemporaryDirectory();
        using var activity = new Activity("Bravo.Tests").Start();

        using (var app = TestHost.CreateReleaseBuilder(appData).Build())
        {
            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Bravo.Desktop.Tests.Logging");
            logger.Log(LogLevel.Warning, default, message, null, (state, _) => state);
        }

        using var applicationLog = new EventLog("Application");
        var entry = Assert.Single(
            applicationLog.Entries.Cast<EventLogEntry>(),
            entry => entry.Message.Contains(message, StringComparison.Ordinal));
        Assert.Equal((".NET Runtime", 1000L), (entry.Source, entry.InstanceId));
        Assert.Contains($"TraceId: {activity.TraceId.ToHexString()}", entry.Message, StringComparison.Ordinal);
    }
}
