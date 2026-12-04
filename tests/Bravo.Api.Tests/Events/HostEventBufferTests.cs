using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Api.Events;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Xunit;

namespace Bravo.Api.Tests.Events;

// FakeTimeProvider advances only when a test tells it to, so if a read completes, the test caused it.
public sealed class HostEventBufferTests : IDisposable
{
    private static readonly TimeSpan s_pollTimeout = TimeSpan.FromSeconds(30);

    private readonly CancellationTokenSource _hostStopping = new();
    private readonly FakeTimeProvider _time = new();
    private readonly HostEventBuffer _buffer;

    public HostEventBufferTests()
    {
        _buffer = CreateBuffer(capacity: 4);
    }

    public void Dispose()
    {
        _hostStopping.Dispose();
    }

    [Fact]
    public async Task ReadAsync_EventsAlreadyAppended_ReturnsThemAtOnceNumberedFromOne()
    {
        Append(3);

        var batch = await _buffer.ReadAsync(after: 0, TestContext.Current.CancellationToken);

        Assert.Equal([1, 2, 3], batch.Events.Select(hostEvent => hostEvent.Number));
        Assert.Equal(3, batch.Next);
    }

    [Fact]
    public async Task ReadAsync_AfterANumber_ReturnsOnlyLaterEvents()
    {
        Append(3);

        var batch = await _buffer.ReadAsync(after: 2, TestContext.Current.CancellationToken);

        Assert.Equal([3], batch.Events.Select(hostEvent => hostEvent.Number));
        Assert.Equal(3, batch.Next);
    }

    [Fact]
    public async Task ReadAsync_NothingNew_WaitsForTheNextEvent()
    {
        Append(1);
        var reading = _buffer.ReadAsync(after: 1, TestContext.Current.CancellationToken);
        var wasWaiting = !reading.IsCompleted;

        Append(1);

        var batch = await reading;
        Assert.True(wasWaiting);
        Assert.Equal([2], batch.Events.Select(hostEvent => hostEvent.Number));
        Assert.Equal(2, batch.Next);
    }

    [Fact]
    public async Task ReadAsync_NoEventYet_WaitsForTheFirstEvent()
    {
        var reading = _buffer.ReadAsync(after: 0, TestContext.Current.CancellationToken);
        var wasWaiting = !reading.IsCompleted;

        Append(1);

        var batch = await reading;
        Assert.True(wasWaiting);
        Assert.Equal([1], batch.Events.Select(hostEvent => hostEvent.Number));
    }

    [Fact]
    public async Task ReadAsync_SeveralReadsWaiting_OneEventCompletesThemAll()
    {
        var first = _buffer.ReadAsync(after: 0, TestContext.Current.CancellationToken);
        var second = _buffer.ReadAsync(after: 0, TestContext.Current.CancellationToken);

        Append(1);

        var batches = await Task.WhenAll(first, second);
        Assert.All(batches, batch => Assert.Single(batch.Events));
    }

    [Fact]
    public async Task ReadAsync_PollTimeoutElapses_ReturnsNoEventAndTheSameNumber()
    {
        Append(2);
        var reading = _buffer.ReadAsync(after: 2, TestContext.Current.CancellationToken);

        _time.Advance(s_pollTimeout);

        var batch = await reading;
        Assert.Empty(batch.Events);
        Assert.Equal(2, batch.Next);
    }

    [Fact]
    public void ReadAsync_BeforeThePollTimeout_KeepsWaiting()
    {
        var reading = _buffer.ReadAsync(after: 0, TestContext.Current.CancellationToken);

        _time.Advance(s_pollTimeout - TimeSpan.FromTicks(1));

        Assert.False(reading.IsCompleted);
    }

    [Fact]
    public async Task ReadAsync_NumberBeyondTheLastEvent_ReturnsAtOnceWithTheLastNumber()
    {
        Append(2);

        var batch = await _buffer.ReadAsync(after: 50, TestContext.Current.CancellationToken);

        Assert.Empty(batch.Events);
        Assert.Equal(2, batch.Next);
    }

    [Fact]
    public async Task Append_MoreEventsThanTheCapacity_DropsTheOldestAndKeepsTheNumbers()
    {
        Append(6);

        var batch = await _buffer.ReadAsync(after: 0, TestContext.Current.CancellationToken);

        Assert.Equal([3, 4, 5, 6], batch.Events.Select(hostEvent => hostEvent.Number));
        Assert.Equal(6, batch.Next);
    }

    [Fact]
    public async Task ReadAsync_HostStopsWhileAReadWaits_ReturnsNoEvent()
    {
        var reading = _buffer.ReadAsync(after: 0, TestContext.Current.CancellationToken);

        await _hostStopping.CancelAsync();

        var batch = await reading;
        Assert.Empty(batch.Events);
        Assert.Equal(0, batch.Next);
    }

    [Fact]
    public async Task ReadAsync_HostAlreadyStopping_DoesNotWait()
    {
        await _hostStopping.CancelAsync();

        var reading = _buffer.ReadAsync(after: 0, TestContext.Current.CancellationToken);

        Assert.True(reading.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task ReadAsync_CallerCancels_Throws()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var reading = _buffer.ReadAsync(after: 0, caller.Token);

        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reading);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Constructor_CapacityNotPositive_Throws(int capacity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateBuffer(capacity));
    }

    private HostEventBuffer CreateBuffer(int capacity)
    {
        var lifetime = Substitute.For<IHostApplicationLifetime>();
        lifetime.ApplicationStopping.Returns(_hostStopping.Token);
        var options = new HostEventBufferOptions { Capacity = capacity, PollTimeout = s_pollTimeout };

        return new HostEventBuffer(Options.Create(options), _time, lifetime);
    }

    private void Append(int count)
    {
        for (var i = 0; i < count; i++)
        {
            _buffer.Append(number => new HostEvent { Number = number, Kind = HostEventKind.Activation });
        }
    }
}
