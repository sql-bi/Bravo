using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.Threading;

internal static class SemaphoreSlimExtensions
{
    extension(SemaphoreSlim semaphore)
    {
        /// <summary>
        /// Waits to enter the semaphore, and leaves it when the returned scope is disposed.
        /// </summary>
        public async ValueTask<Scope> EnterScopeAsync(CancellationToken cancellationToken)
        {
            await semaphore.WaitAsync(cancellationToken);

            return new Scope(semaphore);
        }
    }

    internal readonly struct Scope(SemaphoreSlim semaphore) : IDisposable
    {
        private readonly SemaphoreSlim _semaphore = semaphore;

        public void Dispose()
        {
            _semaphore.Release();
        }
    }
}
