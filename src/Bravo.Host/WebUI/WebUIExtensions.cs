using Microsoft.AspNetCore.Builder;

namespace Bravo.Host.WebUI;

internal static class WebUIExtensions
{
    // The page may load and call only the host. The two exceptions are what the web UI already does: its libraries
    // add inline styles, and its style sheets embed images as data URLs.
    private const string ContentSecurityPolicy =
        "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "object-src 'none'; base-uri 'none'; frame-ancestors 'none'";

    public static IApplicationBuilder UseWebUI(this IApplicationBuilder app)
    {
        app.UseDefaultFiles(new DefaultFilesOptions
        {
            DefaultFileNames = { "index.html" },
        });
        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = context =>
            {
                context.Context.Response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
            },
        });

        return app;
    }
}
