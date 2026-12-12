using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bravo.Host.Authentication;
using Bravo.Host.ErrorHandling;
using Bravo.Host.WebUI;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bravo.Host.Hosting;

public sealed class BravoApplication : IHost, IAsyncDisposable
{
    private readonly WebApplication _app;

    internal BravoApplication(WebApplication app)
    {
        _app = app;

        _app.UseHostFiltering();
        _app.UseErrorHandling();
        _app.UseWebUI();
        _app.UseAuthentication();
        _app.UseAuthorization();

        var api = _app.MapGroup("/api").RequireAuthorization();
        api.MapApplicationApi();
    }

    public IServiceProvider Services => _app.Services;

    public Uri Address
    {
        get
        {
            var address = _app.Urls.SingleOrDefault()
                ?? throw new InvalidOperationException("The application isn't running.");

            return new Uri(address);
        }
    }

    public string ApiToken
    {
        get
        {
            var options = _app.Services.GetRequiredService<IOptionsMonitor<ApiTokenAuthenticationOptions>>();
            return options.Get(ApiTokenAuthenticationDefaults.AuthenticationScheme).Token;
        }
    }

    /// <summary>
    /// Lets tests map their own routes before the application starts.
    /// </summary>
    internal IEndpointRouteBuilder Endpoints => _app;

    public static BravoApplicationBuilder CreateBuilder() => new(new BravoApplicationOptions());

    public static BravoApplicationBuilder CreateBuilder(BravoApplicationOptions options) => new(options);

    public Task StartAsync(CancellationToken cancellationToken = default) => _app.StartAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken = default) => _app.StopAsync(cancellationToken);

    public void Dispose() => ((IDisposable)_app).Dispose();

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
