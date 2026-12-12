using System;
using Bravo.Host.Authentication;
using Bravo.Host.ErrorHandling;
using Bravo.Host.WebUI;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Hosting;

public sealed class BravoApplicationBuilder
{
    private readonly WebApplicationBuilder _builder;

    internal BravoApplicationBuilder(BravoApplicationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // The empty builder reads no environment variables and no settings files, and it gets no command-line
        // arguments, so only the options can change how Bravo runs.
        _builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            EnvironmentName = options.EnvironmentName,
            ContentRootPath = AppContext.BaseDirectory,
        });

        _builder.WebHost.UseLoopbackServer(options.Port);
        _builder.WebHost.UseWebRootPaths(options.WebRootPaths);
        _builder.Services.AddRoutingCore();
        _builder.Services.ConfigureOptions<HttpJsonOptionsSetup>();
        _builder.Services.AddErrorHandling();
        _builder.Services.AddAuthentication().AddApiToken();
        _builder.Services.AddAuthorization();
    }

    public BravoApplication Build()
    {
        return new BravoApplication(_builder.Build());
    }
}
