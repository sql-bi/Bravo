using System;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bravo.Core;
using Bravo.Host.AnalysisServices;
using Bravo.Host.Application;
using Bravo.Host.Authentication;
using Bravo.Host.DataModel;
using Bravo.Host.Diagnostics;
using Bravo.Host.Features.AnalyzeModel;
using Bravo.Host.Features.ExportData;
using Bravo.Host.Features.FormatDax;
using Bravo.Host.Features.ManageDates;
using Bravo.Host.Features.ManageDates.TemplateEditor;
using Bravo.Host.Files;
using Bravo.Host.Links;
using Bravo.Host.Policies;
using Bravo.Host.PowerBI.Desktop;
using Bravo.Host.PowerBI.Service;
using Bravo.Host.Settings;
using Bravo.Host.Startup;
using Bravo.Host.WebUI;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bravo.Host;

internal sealed class BravoHostBuilder
{
    private readonly WebApplicationBuilder _builder;

    public BravoHostBuilder(BravoHostOptions? options = null)
    {
        options ??= new BravoHostOptions();

        // The empty builder avoids implicit configuration sources so the host is configured explicitly and behaves
        // consistently across machines.
        _builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            // Use the application directory rather than the working directory, which depends on the launching process.
            ContentRootPath = AppContext.BaseDirectory,
            // Never set Args: even the empty builder reads it as configuration, so a command line with --urls and
            // --preferHostingUrls could expose the API to the network.
        });

        ConfigureKestrel(options.Port);
        ConfigureHostFiltering();
        Services.AddProblemDetails();
        Services.AddExceptionDetails();
        Services.AddApiKeyAuthentication();
        Services.AddAuthorization();
        Services.AddRoutingCore();
        ConfigureHttpJsonOptions();
        // Expose the API key to the component responsible for launching the web UI.
        Services.AddSingleton(Options.Create(options));
        Services.AddSingleton(options.DataFolder);
        Services.AddSingleton<ApplicationSession>();
        Services.AddSingleton<PickedFiles>();
        Services.AddAnalysisServices();
        Services.AddExportData();
        Services.AddFormatDax();
        Services.AddManageDates();
        Services.AddPolicies();
        Services.AddPowerBIDesktop();
        Services.AddPowerBIService();
        Services.AddSettings();
        Services.AddStartup();
        Services.AddTemplateEditor();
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
        api.MapApplicationEndpoints();
        api.MapLinkEndpoints();
        api.MapSettingsEndpoints();
        api.MapStartupEndpoints();
        api.MapDesktopFileEndpoints();
        api.MapDesktopReportEndpoints();
        api.MapServiceAccountEndpoints();
        api.MapServiceSemanticModelEndpoints();
        api.MapModelEndpoints();
        api.MapAnalyzeModelEndpoints();
        api.MapExportDataEndpoints();
        api.MapFormatDaxEndpoints();
        api.MapManageDatesEndpoints();

        // These routes aren't under /api and have a key of their own, because the published extension can't change.
        app.MapTemplateEditorEndpoints();

        return app;
    }

    private void ConfigureKestrel(int port)
    {
        _builder.WebHost.UseKestrelCore();
        _builder.WebHost.ConfigureKestrel(options =>
        {
            // Bind explicitly to the loopback interface. ListenLocalhost does not support port 0.
            options.Listen(IPAddress.Loopback, port);
        });
    }

    private void ConfigureHostFiltering()
    {
        // Host filtering answers a request for a host name that it doesn't accept with a 400 and an HTML page of its
        // own, the only error of the host that isn't problem details. Bravo's page never gets it, because the browser
        // always reaches the host by an accepted name.
        Services.AddHostFiltering(options =>
        {
            // Restrict accepted host names to prevent DNS rebinding attacks against the localhost API.
            options.AllowedHosts = ["127.0.0.1", "localhost"];
        });
    }

    private void ConfigureHttpJsonOptions()
    {
        Services.ConfigureHttpJsonOptions(options =>
        {
            var serializerOptions = options.SerializerOptions;

            serializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            var enumConverter = new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false);
            serializerOptions.Converters.Add(enumConverter);

            // ASP.NET Core creates these options from the web defaults and doesn't let them be replaced, so this sets
            // every property where JsonSerializerOptions.Strict differs from those defaults, except the camelCase
            // names.
            serializerOptions.PropertyNameCaseInsensitive = false;
            serializerOptions.NumberHandling = JsonNumberHandling.Strict;
            serializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
            serializerOptions.AllowDuplicateProperties = false;
            serializerOptions.RespectNullableAnnotations = true;
            serializerOptions.RespectRequiredConstructorParameters = true;
        });
    }
}
