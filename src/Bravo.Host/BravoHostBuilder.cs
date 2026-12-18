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
        // The empty builder avoids implicit configuration sources so the host is configured explicitly and behaves
        // consistently across machines.
        _builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            // Use the application directory rather than the working directory, which depends on the launching process.
            ContentRootPath = AppContext.BaseDirectory,
        });

        _builder.WebHost.UseKestrelCore();
        _builder.WebHost.ConfigureKestrel(serverOptions =>
        {
            // Bind explicitly to the loopback interface. ListenLocalhost does not support port 0.
            serverOptions.Listen(IPAddress.Loopback, options.Port);
        });
        Services.AddHostFiltering(hostFilteringOptions =>
        {
            // Restrict accepted host names to prevent DNS rebinding attacks against the localhost API.
            hostFilteringOptions.AllowedHosts = ["127.0.0.1", "localhost"];
        });
        Services.AddBravoProblemDetails();
        Services.AddBravoAuthentication(options.ApiKey);
        Services.AddAuthorization();
        Services.AddRoutingCore();
        Services.ConfigureBravoHttpJsonOptions();
        // Expose the API key to the component responsible for launching the web UI.
        Services.AddSingleton(Options.Create(options));
        Services.AddAnalyzeModel();
    }

    public IServiceCollection Services => _builder.Services;

    public WebApplication Build()
    {
        var app = _builder.Build();
        // Register middleware explicitly to ensure host filtering runs before routing, authentication and
        // authorization.
        app.UseHostFiltering();
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseWebUI();

        // Require authentication for all API endpoints. Only Bravo's UI receives the API key.
        // Keep CORS disabled: allowing cross-origin requests would let other websites access the local API.
        var api = app.MapGroup("/api").RequireAuthorization();
        api.MapApplicationApi();
        api.MapAnalyzeModelApi();

        return app;
    }
}
