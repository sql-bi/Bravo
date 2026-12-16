using Microsoft.AspNetCore.Builder;

namespace Bravo.Host.WebUI;

internal static class WebUIApplicationBuilderExtensions
{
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
                    // The web UI's files keep the same names in every build. Without this header, a browser may
                    // go on using a cached copy from an older build without asking the host. With it, the browser
                    // asks every time, and the host answers 304 with no body when the file hasn't changed.
                    context.Context.Response.Headers.CacheControl = "no-cache";
                },
            },
        });
    }
}
