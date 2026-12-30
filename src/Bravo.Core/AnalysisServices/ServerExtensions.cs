using System;
using Microsoft.AnalysisServices.Core;

namespace Bravo.Core.AnalysisServices;

internal static class ServerExtensions
{
    extension(Server server)
    {
        /// <summary>
        /// Asks the engine to cancel the command that this connection is running, if any. The command itself reports
        /// whether the engine canceled it.
        /// </summary>
        public void TryCancelCommand()
        {
            try
            {
                server.CancelCommand();
            }
            catch (Exception)
            {
                // The caller has already given up on the command. If the request fails, the command just goes on.
            }
        }

        /// <summary>
        /// Closes the connection without waiting for the engine. A request that is running fails.
        /// </summary>
        public void TryDisconnect()
        {
            try
            {
                server.Disconnect(endSession: false);
            }
            catch (Exception)
            {
                // Closing a connection that is waiting for a response can throw an exception, but closes it.
            }
        }
    }
}
