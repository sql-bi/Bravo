using System;
using System.Net;
using Microsoft.AspNetCore.Hosting;

namespace Bravo.Api.Server;

public static class LoopbackServerWebHostBuilderExtensions
{
    /// <summary>
    /// Specifies Kestrel as the server for the API. Kestrel listens for HTTP requests on the IPv4 loopback
    /// address, <c>127.0.0.1</c>, on a port that Windows assigns when the host starts.
    /// </summary>
    public static IWebHostBuilder UseLoopbackServer(this IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;

            // Port 0 requests a dynamic port. Kestrel doesn't support dynamic ports with ListenLocalhost.
            // https://learn.microsoft.com/aspnet/core/fundamentals/servers/kestrel/endpoints#use-dynamic-port-binding
            options.Listen(IPAddress.Loopback, port: 0);
        });
    }
}
