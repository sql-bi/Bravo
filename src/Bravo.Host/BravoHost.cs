using System;
using System.Net;
using Bravo.Host.Application;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host;

public static class BravoHost
{
    public static WebApplication Create()
    {
        // The empty builder reads no environment variables, settings files or command-line arguments, so nothing on
        // the user's machine can change how Bravo runs.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            // Otherwise the content root is the current directory, which depends on whatever starts Bravo.
            ContentRootPath = AppContext.BaseDirectory,
        });

        builder.WebHost.UseKestrelCore();
        builder.WebHost.ConfigureKestrel(options =>
        {
            // Port 0 lets the operating system choose a free port. ListenLocalhost doesn't accept port 0.
            options.Listen(IPAddress.Loopback, 0);
        });
        builder.Services.AddRoutingCore();
        builder.Services.ConfigureOptions<JsonOptionsSetup>();

        var app = builder.Build();
        app.UseFileServer();

        var api = app.MapGroup("/api");
        api.MapApplicationApi();

        return app;
    }
}
