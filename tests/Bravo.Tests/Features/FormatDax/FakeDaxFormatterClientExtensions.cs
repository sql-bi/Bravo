using System;
using System.Threading.Tasks;
using Bravo.Tests.Shared;
using Xunit;

namespace Bravo.Tests.Features.FormatDax;

internal static class FakeDaxFormatterClientExtensions
{
    /// <summary>
    /// Checks that Bravo doesn't call the service again. The page never waits longer than this before it sends.
    /// </summary>
    public static async Task AssertNothingElseIsSentAsync(this FakeDaxFormatterClient client, int requestCount)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(700), TestContext.Current.CancellationToken);

        Assert.Equal(requestCount, client.Requests.Count);
    }

    public static Task WaitForRequestsAsync(this FakeDaxFormatterClient client, int count)
    {
        return Wait.UntilAsync(() => client.Requests.Count == count);
    }
}
