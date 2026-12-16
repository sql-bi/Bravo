using System;
using System.Net;
using Bravo.Host.Application;
using Bravo.Host.WebUI;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host;

public static class BravoHost
{
    public static WebApplication Create() => Create(new BravoHostOptions());

    public static WebApplication Create(BravoHostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // The empty builder reads no environment variables, settings files or command-line arguments, so nothing on
        // the user's machine can change how Bravo runs.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            // Otherwise the content root is the current directory, which depends on whatever starts Bravo.
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.WebHost.UseKestrelCore();
        builder.WebHost.ConfigureKestrel(serverOptions =>
        {
            // ListenLocalhost doesn't accept port 0, which is the default.
            serverOptions.Listen(IPAddress.Loopback, options.Port);
        });
        builder.Services.AddHostFiltering(hostFilteringOptions =>
        {
            // Kestrel answers a request whatever host name it was sent to. Without this list, a web page could point
            // its own host name at 127.0.0.1 (DNS rebinding) and the browser would treat Bravo as part of that page's
            // site.
            hostFilteringOptions.AllowedHosts = ["127.0.0.1", "localhost"];
        });
        builder.Services.AddRoutingCore();
        builder.Services.ConfigureOptions<JsonOptionsSetup>();

        var app = builder.Build();
        app.UseHostFiltering();
        app.UseWebUI();

        var api = app.MapGroup("/api");
        api.MapApplicationApi();

        return app;
    }
}
