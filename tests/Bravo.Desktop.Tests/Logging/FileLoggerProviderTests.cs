using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bravo.Desktop.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Bravo.Desktop.Tests.Logging;

public sealed class FileLoggerProviderTests : IDisposable
{
    private static readonly DateTimeOffset s_startTime = new(2026, 11, 22, 10, 30, 15, TimeSpan.FromHours(1));

    private readonly TemporaryDirectory _directory = new();

    public void Dispose()
    {
        _directory.Dispose();
    }

    [Fact]
    public void Constructor_StartTime_NamesTheFileAfterTheUtcStartTimeAndTheProcessId()
    {
        using var provider = CreateProvider();

        Assert.Equal(_directory.Combine($"Bravo-20261122-093015-{Environment.ProcessId}.log"), provider.LogFilePath);
    }

    [Fact]
    public void Constructor_DirectoryThatDoesNotExist_CreatesIt()
    {
        using var provider = CreateProvider(options => options.LogDirectory = _directory.Combine("Logs"));

        Assert.True(File.Exists(provider.LogFilePath));
        Assert.Null(provider.LogFileError);
    }

    [Fact]
    public void Constructor_FilesOfEarlierRuns_KeepsTheNewestOnesAndTheNewFile()
    {
        for (var run = 1; run <= 4; run++)
        {
            File.WriteAllText(_directory.Combine($"Bravo-20261121-0{run}0000-1.log"), "An earlier run.");
        }

        using var provider = CreateProvider(options => options.RetainedFileCountLimit = 3);

        Assert.Equal(
            ["Bravo-20261121-030000-1.log", "Bravo-20261121-040000-1.log", Path.GetFileName(provider.LogFilePath)],
            GetFileNames());
    }

    // Crash reports are written to the same directory and have their own limit.
    [Fact]
    public void Constructor_OtherFilesInTheDirectory_AreNeitherDeletedNorCounted()
    {
        string[] names =
        [
            "Bravo-20261121-010000-1.log",
            "Bravo-20261121-010000-1.crash.json",
            "Bravo-20261121-020000-1.log",
            "Bravo-20261121-030000-1.log",
        ];
        foreach (var name in names)
        {
            File.WriteAllText(_directory.Combine(name), "An earlier run.");
        }

        using var provider = CreateProvider(options => options.RetainedFileCountLimit = 3);

        Assert.Equal(
            [
                "Bravo-20261121-010000-1.crash.json",
                "Bravo-20261121-020000-1.log",
                "Bravo-20261121-030000-1.log",
                Path.GetFileName(provider.LogFilePath),
            ],
            GetFileNames());
    }

    // A file already has the log directory path, so the directory can't be created.
    [Fact]
    public void Constructor_DirectoryThatCannotBeCreated_HasNoLogFileAndDoesNotThrowWhenLogging()
    {
        var path = _directory.Combine("Logs");
        File.WriteAllText(path, "Not a directory.");

        using var provider = CreateProvider(options => options.LogDirectory = path);
        var exception = Record.Exception(() => Log(provider, "Not written."));

        Assert.Null(exception);
        Assert.Null(provider.LogFilePath);
        Assert.IsType<IOException>(provider.LogFileError, exactMatch: false);
    }

    [Fact]
    public void WriteMessage_Message_IsInTheFileWhileTheFileIsOpen()
    {
        using var provider = CreateProvider();

        provider.WriteMessage("A record.");

        Assert.Equal("A record.\r\n", LogFile.ReadAllText(provider.LogFilePath!));
    }

    [Fact]
    public void WriteMessage_NonAsciiText_IsWrittenAsUtf8WithoutAByteOrderMark()
    {
        var provider = CreateProvider();

        provider.WriteMessage("è");
        provider.Dispose();

        Assert.Equal([0xC3, 0xA8, 0x0D, 0x0A], File.ReadAllBytes(provider.LogFilePath!));
    }

    [Fact]
    public void WriteMessage_BeyondTheSizeLimit_WritesANoticeAndNothingElse()
    {
        using var provider = CreateProvider(options => options.FileSizeLimit = 20);

        provider.WriteMessage("Within the limit.");
        provider.WriteMessage("Beyond the limit.");
        provider.WriteMessage("After the limit.");

        var lines = LogFile.ReadAllText(provider.LogFilePath!).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.StartsWith("The log file reached its size limit", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void CreateLogger_FileOpen_IsEnabled()
    {
        using var provider = CreateProvider();

        Assert.True(provider.CreateLogger("Bravo.Tests").IsEnabled(LogLevel.Warning));
    }

    // A logger that is disabled doesn't format a record that the provider would discard.
    [Fact]
    public void CreateLogger_FileNotCreated_IsDisabled()
    {
        var path = _directory.Combine("Logs");
        File.WriteAllText(path, "Not a directory.");

        using var provider = CreateProvider(options => options.LogDirectory = path);

        Assert.False(provider.CreateLogger("Bravo.Tests").IsEnabled(LogLevel.Warning));
    }

    [Fact]
    public void CreateLogger_FileClosedAtTheSizeLimit_IsDisabled()
    {
        using var provider = CreateProvider(options => options.FileSizeLimit = 20);
        var logger = provider.CreateLogger("Bravo.Tests");

        provider.WriteMessage("A message that is longer than the limit.");

        Assert.False(logger.IsEnabled(LogLevel.Warning));
    }

    [Fact]
    public void CreateLogger_ProviderDisposed_IsDisabled()
    {
        var provider = CreateProvider();
        var logger = provider.CreateLogger("Bravo.Tests");

        provider.Dispose();

        Assert.False(logger.IsEnabled(LogLevel.Warning));
    }

    // Another handle locks the file, so the provider can't write to it.
    [Fact]
    public void WriteMessage_WriteFails_ClosesTheFileAndRaisesWriteFailedOnce()
    {
        using var provider = CreateProvider();
        var failures = new List<IOException>();
        provider.WriteFailed += failures.Add;

        using (LogFile.Lock(provider.LogFilePath!))
        {
            provider.WriteMessage("Not written.");
            provider.WriteMessage("Not written either.");
        }

        Assert.Single(failures);
        Assert.False(provider.CreateLogger("Bravo.Tests").IsEnabled(LogLevel.Warning));
        Assert.Empty(LogFile.ReadAllText(provider.LogFilePath!));
    }

    // The handler logs, and logging can throw.
    [Fact]
    public void WriteMessage_WriteFailedHandlerThrows_DoesNotThrow()
    {
        using var provider = CreateProvider();
        provider.WriteFailed += _ => throw new InvalidOperationException("The failure can't be logged.");

        using (LogFile.Lock(provider.LogFilePath!))
        {
            var exception = Record.Exception(() => provider.WriteMessage("Not written."));

            Assert.Null(exception);
        }
    }

    [Fact]
    public void WriteMessage_AfterDispose_DoesNothing()
    {
        var provider = CreateProvider();
        provider.Dispose();

        var exception = Record.Exception(() => provider.WriteMessage("Too late."));

        Assert.Null(exception);
    }

    private FileLoggerProvider CreateProvider(Action<FileLoggerOptions>? configure = null)
    {
        var options = new FileLoggerOptions { LogDirectory = _directory.Path };
        configure?.Invoke(options);

        return new FileLoggerProvider(Options.Create(options), new FakeTimeProvider(s_startTime));
    }

    private string[] GetFileNames()
    {
        return [.. Directory.GetFiles(_directory.Path).Select(file => Path.GetFileName(file)!).Order(StringComparer.Ordinal)];
    }

    private static void Log(FileLoggerProvider provider, string message)
    {
        provider.CreateLogger("Bravo.Tests").Log(LogLevel.Information, default, message, null, (state, _) => state);
    }
}
