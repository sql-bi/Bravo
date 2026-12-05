using System;
using System.Diagnostics;
using Bravo.Desktop.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Bravo.Desktop.Tests.Logging;

public sealed class FileLoggerTests : IDisposable
{
    private const string Category = "Bravo.Api.Problems.BravoExceptionHandler";
    private const string TraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
    private const string Message = "Request GET /releases/latest failed with error code UpdateCheckFailed.";

    private readonly TemporaryDirectory _directory = new();
    private readonly FileLoggerProvider _provider;
    private readonly ILogger _logger;

    public FileLoggerTests()
    {
        var options = new FileLoggerOptions { LogDirectory = _directory.Path };
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 22, 10, 30, 15, 123, TimeSpan.FromHours(1)));
        _provider = new FileLoggerProvider(Options.Create(options), time);
        _logger = _provider.CreateLogger(Category);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _directory.Dispose();
    }

    [Fact]
    public void Log_Record_WritesOneLineThatStartsWithTheUtcTime()
    {
        using var activity = new Activity("Bravo.Tests");
        activity.SetParentId(ActivityTraceId.CreateFromString(TraceId), ActivitySpanId.CreateFromString("00f067aa0ba902b7"));
        activity.Start();

        _logger.Log(LogLevel.Warning, new EventId(1), Message, null, (state, _) => state);

        Assert.Equal($"2026-11-22T09:30:15.123Z Warning {TraceId} {Category}[1] {Message}\r\n", ReadLogFile());
    }

    [Fact]
    public void Log_OutsideAnActivity_WritesAHyphenInPlaceOfTheTraceId()
    {
        _logger.Log(LogLevel.Warning, new EventId(1), Message, null, (state, _) => state);

        Assert.Contains($" Warning - {Category}[1] ", ReadLogFile(), StringComparison.Ordinal);
    }

    // A line that isn't indented starts a record. All its other lines are indented.
    [Fact]
    public void Log_MultilineMessageAndException_IndentsEveryLineAfterTheFirst()
    {
        var exception = new MultilineException("System.Exception: Failed\n   at Bravo.Run()");

        _logger.Log(LogLevel.Warning, new EventId(1), "First\nSecond", exception, (state, _) => state);

        Assert.EndsWith(
            "First\r\n    Second\r\n    System.Exception: Failed\r\n       at Bravo.Run()\r\n",
            ReadLogFile(),
            StringComparison.Ordinal);
    }

    private string ReadLogFile()
    {
        return LogFile.ReadAllText(_provider.LogFilePath!);
    }

    private sealed class MultilineException(string text) : Exception
    {
        private readonly string _text = text;

        public override string ToString()
        {
            return _text;
        }
    }
}
