using Microsoft.AspNetCore.Builder;

namespace Bravo.Host.WebUI;

internal static class WebUIExtensions
{
    // The page can load and call only the host. Inline styles and data: images are allowed because the web UI uses
    // them.
    private const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; " +
        "font-src 'self'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";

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
