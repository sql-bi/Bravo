using System;
using System.Text.Json;
using Bravo.Core.Settings;
using Microsoft.AspNetCore.Hosting.Server;

namespace Bravo.Host.WebUI;

internal static class WebUIServerExtensions
{
    /// <summary>
    /// Returns the address that opens the web UI. Call this method after the host has started, because the server has
    /// no address before that.
    /// </summary>
    public static Uri GetWebUIAddress(this IServer server, string apiKey, Theme theme)
    {
        var themeName = JsonNamingPolicy.CamelCase.ConvertName(theme.ToString());

        // The page needs the API key and the theme before its first API call. They go in the fragment because browsers
        // never send it to a server.
        return new Uri($"{server.Address}/#key={apiKey}&theme={themeName}");
    }
}
