using System;
using System.Linq;
using System.Text.Json;
using Bravo.Core.Settings;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

namespace Bravo.Host.WebUI;

internal static class WebUIServerExtensions
{
    /// <summary>
    /// Returns the address that opens the web UI. Call this method after the host has started, because the server has
    /// no address before that.
    /// </summary>
    public static Uri GetWebUIAddress(this IServer server, string apiKey, Theme theme)
    {
        var hostAddress = server.Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single();
        var themeName = JsonNamingPolicy.CamelCase.ConvertName(theme.ToString());

        // The page needs the API key and the theme before its first API call. They go in the fragment because browsers
        // never send it to a server.
        return new Uri($"{hostAddress}/#key={apiKey}&theme={themeName}");
    }
}
