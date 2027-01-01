using System;
using System.Threading;

namespace Bravo.Host.Features.ManageDates;

/// <summary>
/// Represents how long a request for templates can take.
/// </summary>
/// <param name="WaitForAll">
/// Indicates whether to wait for every file, as long as Windows does. The page first asks without waiting, so that a
/// server that doesn't answer doesn't hold up the templates on the user's computer.
/// </param>
internal sealed record DateTemplatesQuery(bool WaitForAll = false)
{
    public TimeSpan Timeout => WaitForAll ? System.Threading.Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(1);
}
