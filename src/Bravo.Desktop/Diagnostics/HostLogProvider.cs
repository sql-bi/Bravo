using System;
using Bravo.Api.Diagnostics;
using Bravo.Platform.Windows.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Diagnostics;

// A provider of this repository, not a logging library. The runtime libraries of .NET have no logging provider
// that writes to a file (https://learn.microsoft.com/dotnet/core/extensions/logging-providers), and the log file
// needs no more than this provider, LogFileLine and LogFile: a library would add a package for it.
/// <summary>
/// The logger provider that writes each log record to the in-memory buffer and to the log file of the run.
/// </summary>
internal sealed class HostLogProvider(LogBuffer buffer, LogFile? file, TimeProvider timeProvider) : ILoggerProvider
{
    private readonly LogBuffer _buffer = buffer;
    private readonly LogFile? _file = file;
    private readonly TimeProvider _timeProvider = timeProvider;

    public ILogger CreateLogger(string categoryName)
    {
        return new HostLogger(categoryName, _buffer, _file, _timeProvider);
    }

    public void Dispose()
    {
        // Nothing to dispose: HostLog owns the buffer and the file, and closes the file after it has disposed the
        // logger factory.
    }
}
