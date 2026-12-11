using System.Net;
using System.Text.Json.Serialization;
using Bravo.Host.Authentication;
using Bravo.Host.ErrorHandling;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bravo.Host.Hosting;

internal sealed class BravoApplicationBuilder
{
    private readonly WebApplicationBuilder _innerBuilder;

    internal BravoApplicationBuilder(string[] args)
    {
        // Use the empty builder so that only command-line arguments configure the host. The default builder also
        // reads appsettings files and environment variables, which could change the address the host listens on.
        _innerBuilder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        ConfigureServer();
        ConfigureLogging();
        ConfigureServices();
    }

    public BravoApplication Build()
    {
        var app = _innerBuilder.Build();
        return new BravoApplication(app);
    }

    private void ConfigureServer()
    {
        var port = _innerBuilder.Configuration.GetValue("port", 0);
        _innerBuilder.WebHost.UseKestrelCore()
            .ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port));

        _innerBuilder.Services.AddRoutingCore();
        _innerBuilder.Services.AddHostFiltering(options =>
        {
            options.AllowedHosts = ["127.0.0.1", "localhost"];
            options.AllowEmptyHosts = false;
        });
    }

    private void ConfigureLogging()
    {
        // Log to standard error. Standard output is reserved for the connection information.
        _innerBuilder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        _innerBuilder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
    }

    private void ConfigureServices()
    {
        _innerBuilder.Services.ConfigureHttpJsonOptions(options =>
            options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);

        _innerBuilder.Services.AddErrorHandling();
        _innerBuilder.Services.AddAuthentication(ApiTokenAuthenticationDefaults.AuthenticationScheme).AddApiToken();
        _innerBuilder.Services.AddAuthorization();

        if (ParentProcessWatcher.IsEnabled(_innerBuilder.Configuration))
        {
            _innerBuilder.Services.AddHostedService<ParentProcessWatcher>();
        }
    }
}
