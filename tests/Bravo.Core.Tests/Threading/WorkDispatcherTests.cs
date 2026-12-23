using System;
using System.Threading.Tasks;
using Bravo.Core.Threading;
using Xunit;

namespace Bravo.Core.Tests.Threading;

public sealed class WorkDispatcherTests
{
    private readonly WorkDispatcher<string, int> _dispatcher = new();
    private int _startCount;

    [Fact]
    public async Task ScheduleAsync_SharesWorkThatIsStillRunning()
    {
        var work = new TaskCompletionSource<int>();

        var first = _dispatcher.ScheduleAsync("a", _ => Start(work.Task));
        var second = _dispatcher.ScheduleAsync("a", _ => Start(work.Task));
        work.SetResult(1);
        var results = await Task.WhenAll(first, second);

        Assert.Equal([1, 1], results);
        Assert.Equal(1, _startCount);
    }

    [Fact]
    public async Task ScheduleAsync_RunsWorkOfEachKey()
    {
        // This work never ends.
        _ = _dispatcher.ScheduleAsync("a", _ => Start(new TaskCompletionSource<int>().Task));

        var result = await _dispatcher.ScheduleAsync("b", _ => Start(Task.FromResult(2)));

        Assert.Equal(2, result);
        Assert.Equal(2, _startCount);
    }

    [Fact]
    public async Task ScheduleAsync_StartsAgainAfterWorkHasEnded()
    {
        await Assert.ThrowsAsync<TimeoutException>(
            () => _dispatcher.ScheduleAsync("a", _ => Start(Task.FromException<int>(new TimeoutException()))));

        var result = await _dispatcher.ScheduleAsync("a", _ => Start(Task.FromResult(3)));

        Assert.Equal(3, result);
        Assert.Equal(2, _startCount);
    }

    private Task<int> Start(Task<int> work)
    {
        _startCount++;

        return work;
    }
}
