#:project ../src/Bravo.Host/Bravo.Host.csproj
#:property ImplicitUsings=disable
// File-based apps turn on Native AOT by default, which turns off the reflection-based JSON that the API uses.
#:property PublishAot=false

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Host;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace Bravo;

internal static class Program
{
    private static async Task Main()
    {
        // Claude's browser pane passes the port in the PORT environment variable.
        var port = int.Parse(Environment.GetEnvironmentVariable("PORT") ?? "0", CultureInfo.InvariantCulture);
        await using var app = BravoHost.Create(new BravoHostOptions
        {
            Port = port,
        });

        // Serve the web UI from its source folders, so that a new build shows up as soon as the page is reloaded.
        // The host reads its web root when it starts, so the web root can still be replaced here.
        var web = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "..", "web");
        app.Environment.WebRootFileProvider = new CompositeFileProvider(
            new PhysicalFileProvider(Path.Combine(web, "wwwroot")),
            new PhysicalFileProvider(Path.Combine(web, "dist")));

        await app.StartAsync();
        Console.WriteLine($"Bravo is running at {app.Urls.Single()}. Press Ctrl+C to stop.");
        await app.WaitForShutdownAsync();
    }
}
