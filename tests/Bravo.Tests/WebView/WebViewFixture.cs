using System;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bravo.Tests.WebView;

public sealed class WebViewFixture : IAsyncLifetime
{
    private readonly WebApplication _site;
    private readonly UserDataFolders _userDataFolders = new();

    public WebViewFixture()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore();
        builder.WebHost.ConfigureKestrel(serverOptions =>
        {
            serverOptions.Listen(IPAddress.Loopback, 0);
        });
        builder.Services.AddRoutingCore();

        _site = builder.Build();
        _site.MapGet("/", () => Html("<title>Page</title>"));
        _site.MapGet("/script", () => Html("<title>Unchanged</title><script>document.title = 'Changed'</script>"));
        _site.MapGet("/frame", () => Html("<title>Outer</title><iframe src='/'></iframe>"));
        _site.MapGet(
            "/download",
            () => Results.File("download"u8.ToArray(), "application/octet-stream", "download.bin"));
    }

    public Uri Address { get; private set; } = null!;

    public string CreateUserDataFolder()
    {
        return _userDataFolders.Create();
    }

    public async ValueTask InitializeAsync()
    {
        await _site.StartAsync(TestContext.Current.CancellationToken);
        Address = new Uri(_site.Urls.Single());
    }

    public async ValueTask DisposeAsync()
    {
        await _site.StopAsync(TestContext.Current.CancellationToken);
        await _site.DisposeAsync();
        await _userDataFolders.DeleteAsync();
    }

    private static IResult Html(string content)
    {
        return Results.Content("<!DOCTYPE html>" + content, "text/html");
    }
}
