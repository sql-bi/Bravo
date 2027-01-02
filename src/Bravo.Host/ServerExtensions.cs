using System.Linq;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

namespace Bravo.Host;

internal static class ServerExtensions
{
    extension(IServer server)
    {
        /// <summary>
        /// Gets the address of the host, without a trailing slash. Read it only after the host has started, because the
        /// server has no address before that.
        /// </summary>
        public string Address => server.Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();
    }
}
