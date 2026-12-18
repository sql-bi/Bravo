using Microsoft.AspNetCore.Builder;

namespace Bravo.Host.WebUI;

internal static class WebUIApplicationBuilderExtensions
{
    // If markup gets into the page by mistake, its script can't run, and it can't load anything from, or send anything
    // to, another origin.
    private const string ContentSecurityPolicy =
        "default-src 'none'; " +
        "script-src 'self'; " +
        // The page and a library write style elements and attributes as they run. Injected CSS has nowhere to send
        // data, because images, fonts and calls are limited to Bravo's origin.
        "style-src 'self' 'unsafe-inline'; " +
        // The style sheet draws some icons from data: URLs.
        "img-src 'self' data:; " +
        "font-src 'self'; " +
        "connect-src 'self'; " +
        // The help plays its videos in Vimeo's player.
        "frame-src https://player.vimeo.com; " +
        // These three don't fall back to default-src.
        "base-uri 'none'; " +
        "form-action 'none'; " +
        "frame-ancestors 'none'";

    public static IApplicationBuilder UseWebUI(this IApplicationBuilder app)
    {
        return app.UseFileServer(new FileServerOptions
        {
            DefaultFilesOptions =
            {
                DefaultFileNames = ["index.html"],
            },
            StaticFileOptions =
            {
                OnPrepareResponse = context =>
                {
                    var headers = context.Context.Response.Headers;

                    // The web UI's files keep the same names in every build. Without this header, a browser may
                    // go on using a cached copy from an older build without asking the host. With it, the browser
                    // asks every time, and the host answers 304 with no body when the file hasn't changed.
                    headers.CacheControl = "no-cache";

                    // Every file gets the policy, not only index.html: a browser shows an SVG image as a document
                    // when it's opened on its own.
                    headers.ContentSecurityPolicy = ContentSecurityPolicy;
                },
            },
        });
    }
}
