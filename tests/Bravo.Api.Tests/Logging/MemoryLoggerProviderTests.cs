using System;
using System.Diagnostics;
using System.IO;
using Bravo.Api.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Bravo.Api.Tests.Logging;

public sealed class MemoryLoggerProviderTests : IDisposable
{
    private const string Category = "Bravo.Api.Tests.Logging";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 22, 9, 30, 15, TimeSpan.Zero));
    private readonly LogBuffer _buffer = new(Options.Create(new LogBufferOptions()));
    private readonly MemoryLoggerProvider _provider;

    public MemoryLoggerProviderTests()
    {
        _provider = new MemoryLoggerProvider(_buffer, _time);
    }

    public void Dispose()
    {
        _provider.Dispose();
    }

    [Fact]
    public void Log_Message_AppendsARecordWithItsTimeLevelCategoryAndEvent()
    {
        var logger = _provider.CreateLogger(Category);

        logger.Log(LogLevel.Warning, new EventId(3, "FeedUnreachable"), "The feed can't be read.", null, (state, _) => state);

        var record = Assert.Single(_buffer.Read(after: 0).Records);
        Assert.Equal(_time.GetUtcNow(), record.Time);
        Assert.Equal((LogRecordLevel.Warning, Category), (record.Level, record.Category));
        Assert.Equal((3, "FeedUnreachable"), (record.EventId, record.EventName));
        Assert.Equal("The feed can't be read.", record.Message);
    }

    [Fact]
    public void Log_InsideAnActivity_HasTheActivityTraceId()
    {
        using var activity = new Activity("Bravo.Tests").Start();

        Write(LogLevel.Information, "Part of the activity.");

        var record = Assert.Single(_buffer.Read(after: 0).Records);
        Assert.Equal(activity.TraceId.ToHexString(), record.TraceId);
    }

    [Fact]
    public void Log_OutsideAnActivity_HasNoTraceId()
    {
        Write(LogLevel.Information, "Not part of an activity.");

        var record = Assert.Single(_buffer.Read(after: 0).Records);
        Assert.Null(record.TraceId);
    }

    [Fact]
    public void Log_Exception_IncludesTheInnerException()
    {
        var innerException = new IOException("The cause.");
        var exception = new InvalidOperationException("The failure.", innerException);

        Write(LogLevel.Warning, "It failed.", exception);

        var record = Assert.Single(_buffer.Read(after: 0).Records);
        Assert.Contains("The cause.", record.Exception, StringComparison.Ordinal);
    }

    private void Write(LogLevel level, string message, Exception? exception = null)
    {
        _provider.CreateLogger(Category).Log(level, default, message, exception, (state, _) => state);
    }
}
