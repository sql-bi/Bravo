using System;
using System.Net;
using Bravo.Host.Application;
using Bravo.Host.Authentication;
using Bravo.Host.Diagnostics;
using Bravo.Host.Features.AnalyzeModel;
using Bravo.Host.Json;
using Bravo.Host.WebUI;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bravo.Host;

internal sealed class BravoHostBuilder
{
    private readonly WebApplicationBuilder _builder;

    internal BravoHostBuilder(BravoHostOptions options)
    {
        // The empty builder reads no environment variables, settings files or command-line arguments, so nothing on
        // the user's machine can change how Bravo runs.
        _builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            // Otherwise the content root is the current directory, which depends on whatever starts Bravo.
            ContentRootPath = AppContext.BaseDirectory,
        });

        _builder.WebHost.UseKestrelCore();
        _builder.WebHost.ConfigureKestrel(serverOptions =>
        {
            // ListenLocalhost doesn't accept port 0, which is the default.
            serverOptions.Listen(IPAddress.Loopback, options.Port);
        });
        Services.AddHostFiltering(hostFilteringOptions =>
        {
            // Kestrel answers a request whatever host name it was sent to. Without this list, a web page could point
            // its own host name at 127.0.0.1 (DNS rebinding) and the browser would treat Bravo as part of that page's
            // site.
            hostFilteringOptions.AllowedHosts = ["127.0.0.1", "localhost"];
        });
        Services.AddBravoProblemDetails();
        Services.AddBravoAuthentication(options.ApiKey);
        Services.AddAuthorization();
        Services.AddRoutingCore();
        Services.ConfigureBravoHttpJsonOptions();
        // Lets the code that opens the web UI read the API key.
        Services.AddSingleton(Options.Create(options));
        Services.AddAnalyzeModel();
    }

    public IServiceCollection Services => _builder.Services;

    public WebApplication Build()
    {
        var app = _builder.Build();
        // WebApplication adds routing, authentication and authorization by itself, but ahead of everything added
        // here. Adding them by hand keeps host filtering first.
        app.UseHostFiltering();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseWebUI();

        // Only Bravo's own page has the API key, so this turns away every other caller: pages of other sites, pages
        // that other programs on this computer serve, and other users' programs. Never enable CORS on the host: a
        // browser lets a page of another origin send the Authorization header only if the host allows it.
        var api = app.MapGroup("/api").RequireAuthorization();
        api.MapApplicationApi();
        api.MapAnalyzeModelApi();

        return app;
    }
}
