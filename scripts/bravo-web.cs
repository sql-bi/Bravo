#:project ../src/Bravo.Host/Bravo.Host.csproj
#:property ImplicitUsings=disable
// File-based apps turn on Native AOT by default, which turns off the reflection-based JSON that the API uses.
#:property PublishAot=false

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Bravo.Core;
using Bravo.Core.Policies;
using Bravo.Core.PowerBI.Desktop;
using Bravo.Core.Settings;
using Bravo.Core.Telemetry;
using Bravo.Host;
using Bravo.Host.WebUI;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bravo;

internal static class Program
{
    private static async Task Main()
    {
        // Claude's browser pane passes the port in the PORT environment variable.
        var port = int.Parse(Environment.GetEnvironmentVariable("PORT") ?? "0", CultureInfo.InvariantCulture);
        var options = new BravoHostOptions
        {
            Port = port,
        };
        var builder = new BravoHostBuilder(options);
        // The script also runs on Linux, so even on Windows it ignores the open reports, the computer's group policies
        // and what the user chose in the installer.
        builder.Services.AddSingleton<IDesktopInstanceDiscovery, NullDesktopInstanceDiscovery>();
        builder.Services.AddSingleton<IInstallationSettings, NullInstallationSettings>();
        builder.Services.AddSingleton<IPolicyReader, NullPolicyReader>();
        // Shows what goes wrong, such as the exception behind a 500 response, without a line for every request.
        builder.Services.AddLogging(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Warning);
            logging.AddConsole();
        });
        await using var app = builder.Build();

        // Serve the web UI from its source folders, so that a new build shows up as soon as the page is reloaded.
        // The host reads its web root when it starts, so the web root can still be replaced here.
        var web = Path.Combine((string)AppContext.GetData("EntryPointFileDirectoryPath")!, "..", "web");
        app.Environment.WebRootFileProvider = new CompositeFileProvider(
            new PhysicalFileProvider(Path.Combine(web, "wwwroot")),
            new PhysicalFileProvider(Path.Combine(web, "dist")));

        // The window opens the page with the API key in the fragment of its address. A browser opens the address
        // printed below, so the root sends it on to the page with the key. The page then sets its address back to
        // the root, so a reload comes through here again and gets the key of this run.
        app.MapGet("/", (HttpRequest request, IServer server, UserSettingsFile settingsFile) =>
        {
            // A browser sets Sec-Fetch-Site and a page can't change it. "none" means that the user, or Claude's
            // browser pane, opened the address, and "same-origin" means that Bravo's own page reloaded. A page of
            // another site that links to Bravo or shows it in a frame gets the page without the key. Any program
            // on this computer can send the header itself and get the key, so this route belongs in this script
            // and never in Bravo.
            var site = request.Headers["Sec-Fetch-Site"].ToString();
            if (site is not ("none" or "same-origin"))
            {
                return Results.Redirect("/index.html");
            }

            var theme = settingsFile.Read().Settings.Theme;

            return Results.Redirect("/index.html" + server.GetWebUIAddress(options.ApiKey, theme).Fragment);
        });

        await app.StartAsync();
        Console.WriteLine($"Bravo is running at {app.Urls.Single()}. Press Ctrl+C to stop.");
        await app.WaitForShutdownAsync();
    }
}
