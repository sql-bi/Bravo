using System;
using System.IO;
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
    private readonly string _userDataFolders =
        Path.Combine(Path.GetTempPath(), "Bravo.Tests", Path.GetRandomFileName());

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

    /// <summary>
    /// Gives each test a folder of its own, so that it also gets browser processes of its own: tests that end those
    /// processes, or that change what the browser remembers, can't disturb the others.
    /// </summary>
    public string CreateUserDataFolder()
    {
        return Directory.CreateDirectory(Path.Combine(_userDataFolders, Path.GetRandomFileName())).FullName;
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

        // The browsers of the last tests take a moment to end, and until then their folders can't be deleted.
        for (var attempt = 1; attempt <= 20; attempt++)
        {
            try
            {
                Directory.Delete(_userDataFolders, recursive: true);
                break;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
            }
        }
    }

    private static IResult Html(string content)
    {
        return Results.Content("<!DOCTYPE html>" + content, "text/html");
    }
}
