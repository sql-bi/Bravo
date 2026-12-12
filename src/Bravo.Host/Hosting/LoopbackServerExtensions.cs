using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Hosting;

internal static class LoopbackServerExtensions
{
    public static IWebHostBuilder UseLoopbackServer(this IWebHostBuilder builder, int port)
    {
        builder.UseKestrelCore();
        builder.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port));

        // Rejecting requests for any other host name blocks DNS rebinding.
        builder.ConfigureServices(services =>
        {
            services.AddHostFiltering(options =>
            {
                options.AllowedHosts = ["127.0.0.1", "localhost"];
                options.AllowEmptyHosts = false;
            });
        });

        return builder;
    }
}
