using System;
using System.Threading.Tasks;
using Microsoft.AnalysisServices.AdomdClient;

namespace Bravo.Core.AnalysisServices;

internal static class AdomdConnectionExtensions
{
    extension(AdomdConnection connection)
    {
        /// <inheritdoc cref="ServerExtensions.Stop"/>
        public void Stop()
        {
            using var command = connection.CreateCommand();
            Task.Run(() => TryRun(command.Cancel)).Wait(EngineConnection.CancellationTimeout);
            TryRun(() => connection.Close(endSession: false));
        }
    }

    private static void TryRun(Action action)
    {
        try
        {
            action();
        }
        catch (Exception)
        {
            // Closing a connection that is waiting for a response throws an exception, but closes it.
        }
    }
}
