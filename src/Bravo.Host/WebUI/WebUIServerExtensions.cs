using System;
using System.Linq;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

namespace Bravo.Host.WebUI;

internal static class WebUIServerExtensions
{
    /// <summary>
    /// Gets the address that opens the web UI. The server has an address only once the host has started.
    /// </summary>
    public static Uri GetWebUIAddress(this IServer server, string apiKey)
    {
        var hostAddress = server.Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();

        // The page reads the API key from the URL fragment, which browsers never send to the server.
        return new Uri(new Uri(hostAddress), "/#key=" + apiKey);
    }
}
