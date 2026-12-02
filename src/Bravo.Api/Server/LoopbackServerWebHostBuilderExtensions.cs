using System;
using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace Bravo.Api.Server;

public static class LoopbackServerWebHostBuilderExtensions
{
    /// <summary>
    /// Adds Kestrel as the server of the API.
    /// </summary>
    /// <remarks>
    /// It listens for HTTP without TLS on the IPv4 loopback address <c>127.0.0.1</c>, which only programs on this
    /// computer can connect to, and on a port that Windows assigns when the host starts.
    /// </remarks>
    public static IWebHostBuilder UseLoopbackServer(this IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;

            // Port 0 requests a dynamic port. Kestrel does not support a dynamic port with ListenLocalhost, so the
            // endpoint is the IPv4 loopback address alone.
            // https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/endpoints#use-dynamic-port-binding
            options.Listen(IPAddress.Loopback, port: 0);
        });
    }
}
