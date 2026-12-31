using System;
using System.Threading;
using System.Threading.Tasks;

namespace Bravo.Core.AnalysisServices;

/// <summary>
/// Works with an engine over a connection of an Analysis Services client library. The libraries have no asynchronous
/// methods, so this class calls them on another thread.
/// </summary>
internal static class EngineConnection
{
    /// <summary>
    /// Gets how long to wait for an engine to cancel a query. The Power BI service answers in less than half a second,
    /// but without a network the libraries would wait for a minute.
    /// </summary>
    public static TimeSpan CancellationTimeout { get; } = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Opens a connection, runs a function that uses it, and translates the exceptions of the client libraries. If the
    /// call is canceled, this doesn't wait for the connection to open. It always waits for the function to end, because
    /// the caller may have files to clean up, so <paramref name="stop"/> has to end it.
    /// </summary>
    public static async Task<Result<T>> RunAsync<TConnection, T>(
        Func<Result<TConnection>> connect,
        Func<TConnection, Result<T>> function,
        Action<TConnection> stop,
        Func<Exception, Error> createError,
        CancellationToken cancellationToken)
        where TConnection : IDisposable
        where T : notnull
    {
        try
        {
            // WaitAsync stops the wait but not the call.
            var connection = await Task.Run(connect, cancellationToken).WaitAsync(cancellationToken);
            if (!connection.IsSuccess)
            {
                return connection.Error;
            }

            return await Task.Run(() => RunFunction(connection.Value), CancellationToken.None);
        }
        catch (Exception exception)
        {
            // A canceled function can throw any exception. The libraries also cancel their own requests when they take
            // too long, so check who canceled.
            cancellationToken.ThrowIfCancellationRequested();

            return createError(exception);
        }

        Result<T> RunFunction(TConnection connection)
        {
            using (connection)
            // Disposing the registration waits for the callback, so the connection stays valid until it ends.
            using (cancellationToken.Register(() => stop(connection)))
            {
                return function(connection);
            }
        }
    }
}
