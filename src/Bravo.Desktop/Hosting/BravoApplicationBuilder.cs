using System;
using Bravo.Api;
using Bravo.Api.Server;
using Bravo.Core.Hosting;
using Bravo.Desktop.Development;
using Bravo.Platform.Windows.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bravo.Desktop.Hosting;

/// <summary>
/// A builder for <see cref="BravoApplication"/>. The constructor registers the services for every module, which
/// makes it the application's only composition root.
/// </summary>
internal sealed class BravoApplicationBuilder
{
    // Windows gives an application the same amount of time to respond to WM_ENDSESSION.
    // https://learn.microsoft.com/windows/win32/shutdown/shutdown-changes-for-windows-vista
    private static readonly TimeSpan s_shutdownTimeout = TimeSpan.FromSeconds(5);

    private readonly WebApplicationBuilder _innerBuilder;

    internal BravoApplicationBuilder(BravoApplicationOptions options, BravoHostEnvironment environment)
    {
        Environment = environment;

        // The empty builder adds no configuration sources, logging providers, or server, so neither
        // appsettings.json nor environment variables can change how the application behaves.
        _innerBuilder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            ApplicationName = BravoHostEnvironment.ApplicationName,
            EnvironmentName = environment.EnvironmentName,
            ContentRootPath = environment.ContentRootPath,
        });

        // Validate the container at build time so that a missing dependency fails at startup, not on first use.
        _innerBuilder.Host.UseDefaultServiceProvider(provider =>
        {
            provider.ValidateOnBuild = true;
            provider.ValidateScopes = true;
        });
        _innerBuilder.WebHost.UseLoopbackServer();

        Services.AddSingleton(options);
        Services.AddSingleton(environment);

        // The host uses the last registered IHostLifetime, so this registration replaces the console lifetime.
        Services.AddSingleton<IHostLifetime, NullLifetime>();
        Services.Configure<HostOptions>(host => host.ShutdownTimeout = s_shutdownTimeout);

        Services.AddSingleton<IInstallationReader, RegistryInstallationReader>();
        Services.AddSingleton<IMainForm, MainForm>();
        Services.AddApi();

        // The web UI in the main window and the API have different origins, so the API's CORS policy must allow
        // the web UI origin.
        Services.Configure<ApiOptions>(api => api.AllowedOrigins.Add(MainForm.Origin));

        if (environment.IsDevelopment())
        {
            AddDevelopmentOptions(options);
        }
    }

    /// <summary>
    /// Gets information about the environment the application is running in.
    /// </summary>
    public BravoHostEnvironment Environment { get; }

    public IServiceCollection Services => _innerBuilder.Services;

    public ILoggingBuilder Logging => _innerBuilder.Logging;

    public BravoApplication Build()
    {
        var app = _innerBuilder.Build();
        app.UseApi();

        return new BravoApplication(app);
    }

    private void AddDevelopmentOptions(BravoApplicationOptions options)
    {
        if (options.AllowedOrigin is { } origin)
        {
            Services.Configure<ApiOptions>(api => api.AllowedOrigins.Add(origin));
        }

        if (options.ConnectionFilePath is not null)
        {
            Services.AddHostedService<ConnectionFileWriter>();
        }
    }
}
