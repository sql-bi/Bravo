using System;
using System.Collections.Generic;
using System.Threading;

namespace Bravo.Core.Activation;

/// <summary>
/// The bounded queue that every activation request goes through.
/// </summary>
/// <remarks>
/// Any number of producers post requests, and a single consumer reads them in the order in which they were
/// posted. A request posted before the consumer starts waits for it.
/// </remarks>
public interface IActivationChannel
{
    /// <summary>
    /// Adds a request without waiting.
    /// </summary>
    /// <remarks>
    /// A request that is not accepted is discarded.
    /// </remarks>
    ActivationPostResult Post(ActivationRequest request);

    /// <summary>
    /// Returns the requests in the order in which they were posted.
    /// </summary>
    /// <remarks>
    /// The sequence ends when the channel is completed and empty.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The queue already has its consumer.</exception>
    IAsyncEnumerable<ActivationRequest> ReadAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Completes the channel: from now on <see cref="Post"/> returns <see cref="ActivationPostResult.Closed"/>.
    /// </summary>
    void Complete();
}
