using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AnalysisServices;
using Microsoft.AnalysisServices.Tabular;
using Database = Microsoft.AnalysisServices.Tabular.Database;
using Server = Microsoft.AnalysisServices.Core.Server;

namespace Bravo.Core.AnalysisServices;

internal static class DatabaseExtensions
{
    private static readonly TimeSpan s_cancellationInterval = TimeSpan.FromSeconds(1);

    extension(Database database)
    {
        /// <summary>
        /// Updates the model, saves all the changes in one transaction and waits for the engine to say how it ended. If
        /// the update returns an error, nothing is saved. Canceling asks the engine to discard the changes. If it has
        /// already accepted them, this returns the result of the update.
        /// </summary>
        /// <param name="update">Changes the model.</param>
        /// <param name="createRefusal">Creates the error for changes that the engine or the library refuses.</param>
        /// <param name="cancellationToken">The token that cancels the changes.</param>
        /// <exception cref="OperationCanceledException">The changes were canceled, so nothing was saved.</exception>
        public Result<T> Update<T>(
            Func<Model, Result<T>> update,
            Func<Exception, Error> createRefusal,
            CancellationToken cancellationToken)
            where T : notnull
        {
            Result<T> result;
            // The first use of the model reads it from the engine, which can take a long time. Nothing has been changed
            // yet, so closing the connection is safe.
            using (cancellationToken.Register(database.Server.TryDisconnect))
            {
                result = update(database.Model);
            }

            if (!result.IsSuccess)
            {
                return result;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var completion = new TaskCompletionSource();
            using var registration = cancellationToken.Register(
                () => Task.Run(() => CancelSaving(database.Server, completion.Task), CancellationToken.None));

            try
            {
                // The library doesn't check for conflicts. If another program changed the same property after this
                // model was read, or the engine was still working on that change, this overwrites it.
                database.Model.SaveChanges();

                return result;
            }
            catch (Exception exception) when (IsRefusal(exception))
            {
                cancellationToken.ThrowIfCancellationRequested();

                return createRefusal(exception);
            }
            // The connection was lost, or something went wrong after the engine had accepted the changes.
            catch (Exception exception)
            {
                return AnalysisServicesErrors.UpdateUnconfirmed(exception);
            }
            finally
            {
                completion.SetResult();
            }
        }
    }

    /// <summary>
    /// Asks the engine to discard the changes until it answers. Never close the connection at this point: the engine
    /// sometimes saves the changes all the same, and nobody would know.
    /// </summary>
    private static void CancelSaving(Server server, Task completion)
    {
        do
        {
            // The engine ignores a request that arrives before the changes do, so repeat it.
            server.TryCancelCommand();
        }
        while (!completion.Wait(s_cancellationInterval));
    }

    /// <summary>
    /// Determines whether an exception means that nothing was saved, because the engine refused the changes or the
    /// library did before it sent them. Once the engine has accepted them, the library may read the model again. An
    /// error of that request doesn't have the changes in it.
    /// </summary>
    private static bool IsRefusal(Exception exception)
    {
        return exception is OperationException { XmlaRequest: not null }
            or CompatibilityViolationException
            or InvalidOperationException
            or TomValidationException;
    }
}
