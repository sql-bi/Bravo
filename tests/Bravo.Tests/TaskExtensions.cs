using System;
using System.Threading.Tasks;
using Xunit;

namespace Bravo.Tests;

internal static class TaskExtensions
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    public static Task WithTimeout(this Task task)
    {
        return task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
    }

    public static Task<T> WithTimeout<T>(this Task<T> task)
    {
        return task.WaitAsync(s_timeout, TestContext.Current.CancellationToken);
    }
}
