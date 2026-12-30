using System.Threading.Tasks;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Tests;

internal static class TaskExtensions
{
    public static Task WithTimeout(this Task task)
    {
        return task.WaitAsync(Wait.Timeout, TestContext.Current.CancellationToken);
    }

    public static Task<T> WithTimeout<T>(this Task<T> task)
    {
        return task.WaitAsync(Wait.Timeout, TestContext.Current.CancellationToken);
    }
}
