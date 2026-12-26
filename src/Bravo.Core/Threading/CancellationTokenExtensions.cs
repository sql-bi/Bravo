using System;
using System.Threading;

namespace Bravo.Core.Threading;

internal static class CancellationTokenExtensions
{
    extension(CancellationToken token)
    {
        /// <summary>
        /// Creates a token source that is canceled when this token is canceled or when the timeout expires.
        /// </summary>
        public CancellationTokenSource CreateLinkedTokenSource(TimeSpan timeout)
        {
            var source = CancellationTokenSource.CreateLinkedTokenSource(token);
            source.CancelAfter(timeout);

            return source;
        }
    }
}
