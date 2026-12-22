using Microsoft.AspNetCore.Builder;

namespace Bravo.Host.WebUI;

internal static class WebUIApplicationBuilderExtensions
{
    // If markup gets into the page by mistake, the policy stops its script from running and keeps it from loading
    // anything from another origin or sending anything to one. When the page needs something from another origin, such
    // as a frame, add that origin to the matching directive below and to the header's test.
    private const string ContentSecurityPolicy =
        "default-src 'none'; " +
        "script-src 'self'; " +
        // The page and json-formatter-js add style elements and style attributes at run time. Injected CSS still can't
        // send data anywhere, because images, fonts and requests can only go to Bravo's origin.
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
