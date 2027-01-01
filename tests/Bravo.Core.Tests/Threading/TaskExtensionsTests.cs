using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Core.Threading;
using Xunit;

namespace Bravo.Core.Tests.Threading;

public sealed class TaskExtensionsTests
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TryWait_ReturnsWhetherTaskHasFinished()
    {
        var source = new TaskCompletionSource();

        Assert.False(await source.Task.TryWaitAsync(TimeSpan.FromMilliseconds(1), CancellationToken));

        source.SetResult();
        Assert.True(await source.Task.TryWaitAsync(TimeSpan.FromMilliseconds(1), CancellationToken));
    }

    [Fact]
    public async Task TryWait_ReturnsTrueIfTaskFinishesJustAfterTimeout()
    {
        var source = new TaskCompletionSource();
        var context = new PausedSynchronizationContext();
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        var waiting = source.Task.TryWaitAsync(TimeSpan.FromMilliseconds(1), CancellationToken);
        SynchronizationContext.SetSynchronizationContext(previousContext);

        // The time is up, but the method hasn't noticed yet.
        var resume = await context.Continuation;
        source.SetResult();
        resume();

        Assert.True(await waiting);
    }

    [Fact]
    public async Task TryWait_ThrowsExceptionOfTask()
    {
        var task = Task.FromException(new IOException());

        await Assert.ThrowsAsync<IOException>(
            () => task.TryWaitAsync(TimeSpan.FromSeconds(1), CancellationToken));
    }

    /// <summary>
    /// Holds the code after an <see langword="await"/> until the test lets it run.
    /// </summary>
    private sealed class PausedSynchronizationContext : SynchronizationContext
    {
        private readonly TaskCompletionSource<Action> _continuation =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<Action> Continuation => _continuation.Task;

        public override void Post(SendOrPostCallback callback, object? state)
        {
            _continuation.SetResult(() => callback(state));
        }
    }
}
