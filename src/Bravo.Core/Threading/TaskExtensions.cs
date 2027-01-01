using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Threading;

internal static class TaskExtensions
{
    extension(Task)
    {
        /// <summary>
        /// Runs code that can block for a long time, such as reading a file from a server that doesn't answer, on a
        /// thread of its own. Otherwise, a handful of blocked calls could use up the thread pool and delay every other
        /// request.
        /// </summary>
        public static Task<T> RunBlocking<T>(Func<T> function)
        {
            return Task.Factory.StartNew(
                function,
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }
    }

    extension(Task task)
    {
        /// <summary>
        /// Waits for the task for no longer than the given time. Returns a value indicating whether it has finished.
        /// </summary>
        public async Task<bool> TryWaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            try
            {
                await task.WaitAsync(timeout, cancellationToken);

                return true;
            }
            // The task may also finish just after the time is up.
            catch (TimeoutException) when (!task.IsFaulted)
            {
                return task.IsCompleted;
            }
        }
    }
}
