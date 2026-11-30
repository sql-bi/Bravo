using System;
using System.Collections.Generic;
using System.Threading;

namespace Bravo.Core.Activation;

/// <summary>
/// The bounded queue that every activation request goes through. Any number of producers post requests, and a
/// single consumer reads them in the order in which they were posted. A request posted before the consumer
/// starts waits for it.
/// </summary>
public interface IActivationChannel
{
    /// <summary>
    /// Adds a request without waiting. A request that is not accepted is discarded.
    /// </summary>
    ActivationPostResult Post(ActivationRequest request);

    /// <summary>
    /// Returns the requests in the order in which they were posted. The sequence ends when the channel is
    /// completed and empty.
    /// </summary>
    /// <exception cref="InvalidOperationException">The queue already has its consumer.</exception>
    IAsyncEnumerable<ActivationRequest> ReadAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Completes the channel: from now on <see cref="Post"/> returns <see cref="ActivationPostResult.Closed"/>.
    /// </summary>
    void Complete();
}
