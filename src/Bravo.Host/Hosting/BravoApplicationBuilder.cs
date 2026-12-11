using System;
using Bravo.Host.Authentication;
using Bravo.Host.ErrorHandling;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Bravo.Host.Hosting;

public sealed class BravoApplicationBuilder
{
    private readonly WebApplicationBuilder _builder;

    internal BravoApplicationBuilder(string[] args)
    {
        // Use the empty builder so that environment variables and settings files can't change how Bravo runs.
        _builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        _builder.WebHost.UseLoopbackServer();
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
