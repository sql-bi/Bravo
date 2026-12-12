using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;

namespace Bravo.Host.WebUI;

internal static class WebUIExtensions
{
    // The page can load and call only the host. Inline styles and data: images are allowed because the web UI uses
    // them.
    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "font-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

    /// <summary>
    /// Serves the web root from the given folders. ASP.NET Core's <c>UseStaticWebAssets</c> replaces the web root
    /// provider the same way.
    /// </summary>
    public static IWebHostBuilder UseWebRootPaths(this IWebHostBuilder builder, IReadOnlyList<string> paths)
    {
        if (paths.Count > 0)
        {
            builder.ConfigureAppConfiguration((context, _) =>
            {
                var providers = paths.Select(path => new PhysicalFileProvider(path));
                context.HostingEnvironment.WebRootFileProvider = new CompositeFileProvider(providers);
            });
        }

        return builder;
    }

    public static IApplicationBuilder UseWebUI(this IApplicationBuilder app)
    {
        return app.UseFileServer(new FileServerOptions
        {
            StaticFileOptions =
            {
                OnPrepareResponse = context =>
                {
                    context.Context.Response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
                },
            },
        });
    }
}
